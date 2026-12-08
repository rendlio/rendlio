using System.Globalization;
using System.Text;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>Which of FS-13 §4's two gates a <c>harness run</c> invocation is.</summary>
internal enum RunMode
{
    /// <summary>FS-13 §4.2 — the nightly full-corpus run, with the baseline ratchet and the freeze.</summary>
    Nightly,

    /// <summary>FS-13 §4.1 rule 2 — the PR-time smoke set, under a ten-minute budget.</summary>
    Smoke,
}

/// <summary>
/// FS-13 §7's <c>harness run (--nightly | --smoke)</c>: §4.1 rule 2 and the whole of §4.2.
/// </summary>
/// <remarks>
/// <para><strong>One verb, two modes, one gate.</strong> §4.1 rule 2 and §4.2 differ in three things
/// and nothing else: which files run (<c>smoke: true</c> versus the whole corpus), whether a
/// wall-clock budget applies, and whether the run may write back. The comparison itself — rule 2's
/// key, rule 3's regression test and its waiver clause, rule 4's ratchet — is
/// <see cref="NightlyGate"/>'s and is the same arithmetic in both, which is the point: a PR gate
/// that judged bands by a different rule than the nightly would fail things the nightly passes.</para>
/// <para><strong>Only the nightly writes.</strong> §4.2 rule 4 updates the baseline and rule 3
/// freezes merges and files an issue. §4.1 is a read of the same baseline on a runner that has a
/// pull request checked out, so the smoke mode touches neither
/// <c>spec/corpus-baseline.json</c> nor <c>spec/merge-freeze.json</c>: a PR branch that ratcheted
/// the baseline would be a PR that raised its own bar, and one that froze main would let any branch
/// stop the queue.</para>
/// <para><strong>It files no issue and pushes no commit.</strong> Both are the workflow's, through
/// the <c>gh</c> CLI and <c>git</c>. This project starts no process (its csproj states it), so what
/// it does is write the documents those steps read: the gate verdict, the issue body, the job
/// summary, the updated baseline and the freeze marker. Everything a reader of a red nightly needs
/// is in a file on disk rather than in a shell line inside a YAML.</para>
/// <para><strong>What it answers today.</strong> <see cref="ScoreRun"/> refuses every corpus file
/// with exit 2 before rendering anything — on RUBRIC §12's signature until 2026-11-27 (RE-1144), on
/// the unpinned oracle build until the rig was commissioned the same day (RE-1143), and on FS-13
/// §2.5's font-profile lock since — and this verb's whole answer over any corpus
/// is that refusal with one line naming it. That is the intended answer either way: a gate that
/// produced bands it had not measured would be reporting a clean corpus.</para>
/// </remarks>
internal static class NightlyRun
{
    /// <summary>The verb's own options, as FS-13 §7 writes them.</summary>
    /// <param name="Mode">Which of §4's two gates this invocation is.</param>
    internal sealed record Options(RunMode Mode);

    /// <summary>The directory under <c>paths.runs</c> a mode writes its gate documents to.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns><c>nightly</c> or <c>smoke</c> — the token FS-13 §1.2 names the directory by.</returns>
    internal static string Token(RunMode mode) => mode == RunMode.Nightly ? "nightly" : "smoke";

    /// <summary>The machine-readable gate verdict (FS-13 §1.2).</summary>
    internal const string GateFileName = "gate.json";

    /// <summary>The body FS-13 §4.2 rule 3's auto-filed issue is created from.</summary>
    internal const string IssueFileName = "issue.md";

    /// <summary>The run summary the workflow appends to its job summary.</summary>
    internal const string SummaryFileName = "summary.md";

    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="corpusRoot">The corpus root this run works over.</param>
    /// <param name="corpusName">That root, as output names it.</param>
    /// <param name="options">The verb's options.</param>
    /// <param name="clock">The run clock — FS-13 §4.1's budget and §4.2's waiver expiry.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <param name="isolation">
    /// Which of FS-13 §1.6's two worlds this run is in, as <c>Program</c> resolved it once from the
    /// machine name — not the store itself, which this verb has no use for and is therefore not
    /// given. It decides nothing about which tier is measured: the answer to that is the public one
    /// on every machine, below. It is here so the run can SAY so, and so that the row asserting it
    /// is driven by a run that believes it is on the registered machine rather than by one that was
    /// never told.
    /// <para>Required, with no default, and that is the point rather than an oversight: a caller
    /// that could omit it would be silently a public-mode run, which is exactly how the row above
    /// came to be asserted of a run that had never been told where it stood. Every caller states
    /// its world; <c>IsolationMode.Public</c> is what a caller with no machine name passes, and it
    /// passes it deliberately.</para>
    /// </param>
    /// <param name="adapters">How to build the engine adapter, or null for the Rendlio Sheets CLI.</param>
    /// <param name="fileBudget">
    /// FS-13 §3's per-file budget, forwarded to every leg, or null for
    /// <see cref="RunBudget.PerFile"/>. The nightly has no budget of its own: §3's bounds one file
    /// and the two gates are the same scoring run under two profiles, so a cap here would let
    /// <c>harness score</c> and <c>run --nightly</c> disagree about whether a file has a verdict.
    /// </param>
    /// <param name="ct">Cancellation, threaded into every leg.</param>
    /// <returns>The FS-13 §4.2 exit code.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    internal static async Task<int> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        string corpusRoot,
        string corpusName,
        Options options,
        IRunClock clock,
        TextWriter stdout,
        TextWriter stderr,
        IsolationMode isolation,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters = null,
        TimeSpan? fileBudget = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(corpusRoot);
        ArgumentNullException.ThrowIfNull(corpusName);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        string verb = "harness run --" + Token(options.Mode);

        if (isolation == IsolationMode.Confidential)
        {
            // Said, rather than left to be inferred from what the run did not measure. `Program` has
            // already announced confidential-runner mode on stderr by the time this verb starts, and
            // this gate then reads the public tier and no store — so a log that stopped at the first
            // line would tell an operator on the registered machine that their run was in a world it
            // did not measure in. First of this verb's lines, for the reason the announcement itself
            // is first: a log has to say which world a verdict was produced in before it reports one.
            // The section is the running mode's own — §4.2 for the nightly, §4.1 rule 2 for the
            // smoke gate — because this line prints under either and a fixed §4.2 would cite the
            // other gate's section to half its readers. Both gates do gate on the same committed
            // document: the comparison is `NightlyGate`'s in both, which is this verb's whole
            // reason for being one verb.
            stderr.WriteLine(
                verb + ": the confidential tier is not read by this gate. "
                    + (options.Mode == RunMode.Nightly ? "§4.2" : "§4.1 rule 2") + " gates on "
                    + BandBaseline.RelativePath + ", which is committed, so a confidential file has"
                    + " no row there to be measured against (FS-13 OPEN-34).");
        }

        // The two committed gate inputs, read BEFORE anything is scored. A baseline or a waiver list
        // that will not parse makes the gate unable to have an opinion about whatever the run then
        // measures, and finding that out after a full corpus render would burn the run to say so.
        BandBaseline.Result baseline = BandBaseline.Load(repoRoot);
        if (baseline.Document is null)
        {
            return Refuse(verb, baseline.Findings, stderr);
        }

        if (config.FontProfiles.Count == 0)
        {
            // §4.1 and §4.2 both say "both profiles". A run under none would produce an empty gate
            // that passed, which is the one outcome worse than a failing one. Ahead of the waivers,
            // because a waiver names a profile and is checked against this list: with the list empty
            // every waiver would be refused, and the run would blame the waiver file for the config.
            stderr.WriteLine(
                verb + ": " + RepoLocator.ConfigRelativePath + " pins no font profile, so FS-13 §2.5"
                    + " has nothing for either gate to measure under.");
            return Program.ExitInfrastructure;
        }

        RegressionWaivers.Result waivers = RegressionWaivers.Load(repoRoot, config.FontProfiles);
        if (waivers.Waivers is null)
        {
            return Refuse(verb, waivers.Findings, stderr);
        }

        IReadOnlyList<string>? ids = options.Mode == RunMode.Smoke
            ? SmokeSet(corpusRoot, corpusName, verb, stderr)
            : null;

        if (options.Mode == RunMode.Smoke && ids is null)
        {
            return Program.ExitInfrastructure;
        }

        var measured = new List<MeasuredBand>();
        var worst = new Dictionary<string, IReadOnlyList<ScoreFinding>>(StringComparer.Ordinal);

        // The pairs a leg met and could not measure, as (fileId, profile) — the same key the freeze
        // marker and the gate are written in, because the whole point of collecting them is that
        // they are comparable with what the gate DID measure.
        var unmeasured = new List<MergeFreezeEntry>();

        // The profiles whose leg produced no band at all. A leg refuses on its own — §2.5's font
        // lock is per profile — so one profile's lock can fail while the other scores the whole
        // corpus, and the gate that follows is then a gate over half the measurements the verdict's
        // first line implies. Nothing is corrupted by it (the unscored profile's pairs are
        // unmeasured, so they are carried and cannot lift a freeze), which is exactly why it has to
        // be SAID: the failure mode is a reader believing a partial gate was a whole one.
        var silent = new List<string>();
        int legs = Program.ExitPass;

        foreach (string profile in config.FontProfiles)
        {
            ct.ThrowIfCancellationRequested();

            ScoreRun.Outcome leg = await ScoreRun
                .ExecuteAsync(
                    repoRoot,
                    config,

                    // The public tier and no store, on every machine. §4.2 gates on a band baseline
                    // and `spec/corpus-baseline.json` is committed, so a confidential file has no
                    // comparable row and cannot acquire one — FS-13 OPEN-34 is where that is
                    // decided, and until it is, a nightly refuses a CNF entry exactly as it did
                    // before a store existed.
                    //
                    // `isolation` is deliberately not consulted here, and the store is deliberately
                    // not a parameter of this method: the roots below are composed rather than
                    // narrowed from a policy, so there is nothing here for a later edit to pass
                    // through. Threading the store in — from the machine name, from a policy, from
                    // anywhere — is the change OPEN-34 has to decide first, and
                    // `ConfidentialStoreTests.A_nightly_reads_…` is the row that would redden.
                    TierRoots.PublicOnly(repoRoot, config, corpusRoot, corpusName),
                    IsolationPolicy.Public,
                    new ScoreRun.Options(profile, ids),
                    stdout,
                    stderr,
                    adapters,
                    fileBudget,
                    ct)
                .ConfigureAwait(false);

            // The highest code wins, for `competitors`' reason: a leg that exited 2 produced no
            // verdict at all, so a run reporting 1 over it would describe a partial gate as a
            // complete one. FS-13 §4.2 does not order its three codes; this repo's own rule — a run
            // that judged nothing never exits 0 — does.
            legs = Math.Max(legs, leg.ExitCode);

            if (leg.Scored.Count == 0)
            {
                silent.Add(profile);
            }

            foreach (ScoreRun.Scored file in leg.Scored)
            {
                measured.Add(new MeasuredBand(file.Id, profile, file.Band, file.Criticals));
                worst[file.Id + " " + profile] = file.WorstFindings;
            }

            foreach (string id in leg.Unmeasured)
            {
                unmeasured.Add(new MergeFreezeEntry(id, profile));
            }
        }

        // A LEG CAN NOW EXIT 2 HAVING MEASURED MOST OF THE CORPUS, so the question this branch asks
        // is whether anything was measured and no longer what the legs' codes were. Until a crash
        // could be survived the two were the same question — every exit 2 came from `ScoreRun`'s own
        // `Refused()`, which returns no rows — and reading the code was reading the rows. A leg that
        // scored 359 files and crashed on one is the case that broke it: gating nothing over it
        // would throw away 359 real bands, never run `NightlyGate`, leave a genuine regression among
        // them unreported and unfiled, and — worst of the four — never reach §4.2 rule 4's
        // carry-forward, so the crashed pair would not be recorded as unmeasured either. The pairs
        // it did measure are measured, and a gate over them is a gate over them.
        //
        // Both halves, and not `measured.Count == 0` alone: a leg on which every entry ERRORED exits
        // 1 with no rows, and that run has always gone on to write an empty gate, carry the whole
        // freeze forward and exit 1. Narrowing to the infrastructure code keeps it there — this
        // branch is for a run with no verdict to give, not for every run with no band.
        if (legs == Program.ExitInfrastructure && measured.Count == 0)
        {
            // Nothing was judged, so there is nothing to gate and nothing to write back. The
            // reason is whichever upstream refusal fired, and it is already on stderr above this
            // line; naming the class of reason here means the workflow's log says why rather than
            // leaving the reader to find it in a score leg. Deliberately NOT naming a particular
            // gate: this line outlived that once already — it said "the rubric-signature gate"
            // until RUBRIC §12 was signed (RE-1144) — and the gate that answers has moved twice
            // since, to the oracle pin and then, once that was set too (RE-1143), to FS-13 §2.5's
            // font-profile lock. Naming one here would only start that over.
            stderr.WriteLine(
                verb + ": no band was produced, so FS-13 §4.2's comparison did not run and neither"
                    + " the baseline nor the freeze marker was touched. The reason is the refusal"
                    + " above, and stopping here is the intended answer — a gate that compared"
                    + " bands it never measured would be reporting a clean corpus.");
            return Program.ExitInfrastructure;
        }

        GateResult gate = NightlyGate.Evaluate(
            measured,
            baseline.Document,
            waivers.Waivers,
            // The config's attestation, and not a second parse of docs/RUBRIC.md.
            // RubricSignatureGate has already refused to let any band exist unless the two are equal
            // (it is checked on every run, fixture ones included), so by the time a band reaches
            // here they are one value — and a gate whose whole job is not to have opinions of its
            // own should not be re-reading the document those opinions would come from.
            config.Rubric.Version,
            clock.Today);

        foreach (HarnessDiagnostic diagnostic in gate.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        bool overBudget = options.Mode == RunMode.Smoke
            && RunBudget.Exceeded(clock.Elapsed, RunBudget.Smoke);

        if (overBudget)
        {
            stderr.WriteLine(
                Hrn.BudgetExceeded(RunBudget.Spell(clock.Elapsed), RunBudget.Spell(RunBudget.Smoke)).Line);
            stderr.WriteLine(
                "  FS-13 §4.1 rule 2 budgets the smoke set at under ten minutes. Either the set has"
                    + " grown past what a PR gate can carry or the runner has: trim the `smoke: true`"
                    + " sidecars, or move the file to the nightly (§4.2).");
        }

        // Built by the legs above and read from here on, so it crosses into its interface once and
        // is typed from here exactly as `freeze.Carried` is — the verdict is handed two lists of the
        // same kind of thing and must not be able to tell them apart by type.
        IReadOnlyList<MergeFreezeEntry> notMeasured = unmeasured;

        // Frozen into its interface here for `notMeasured`'s reason, and for one of its own: CA1859
        // reads a `List` argument as a promise that the parameter could be concrete, and the
        // verdict's other two unmeasured lists are interfaces — a signature mixing the two would
        // say the lists differ in kind when they differ only in how they were built.
        IReadOnlyList<string> silentProfiles = silent;

        // A run that could not measure part of the corpus is not a passing run, and the job summary
        // says so in the one word it has. It is NOT thereby a gate failure — that distinction is the
        // exit code's, three lines down.
        bool failed = gate.Failed
            || overBudget
            || legs == Program.ExitGateFailure
            || legs == Program.ExitInfrastructure;

        FreezeOutcome freeze = Write(repoRoot, config, options.Mode, gate, worst, failed, stderr);

        ConfidentialIsolation.WriteLines(
            stdout,
            Verdict(
                verb,
                corpusName,
                config,
                gate,
                freeze.Carried,
                notMeasured,
                silentProfiles,
                freeze.Frozen,
                options.Mode,
                clock));

        // Infrastructure outranks gate failure, this repo's rule and not an order FS-13 §4.2 states
        // — the same precedence the legs above are folded with. A run that did not measure part of
        // the corpus has not gated that part, and exit 1 would report a partial gate as a complete
        // one. What it is NOT is a reason to withhold the gate over the part it did measure: that
        // has been written above, freeze and baseline and all.
        if (legs == Program.ExitInfrastructure)
        {
            return Program.ExitInfrastructure;
        }

        return failed ? Program.ExitGateFailure : Program.ExitPass;
    }

    /// <summary>
    /// The ids FS-13 §4.1 rule 2's smoke set names: every entry whose sidecar reads <c>smoke: true</c>.
    /// </summary>
    /// <returns>The ids in scan order, or null when the set cannot be formed.</returns>
    /// <remarks>
    /// A sidecar that will not read is skipped here and NOT reported: §1.3's rules belong to
    /// <c>harness validate</c>, which the PR gate runs before this verb for exactly that reason, and
    /// a second opinion here would give one corpus problem two codes. What is refused is an EMPTY
    /// set — a smoke gate that measured nothing must never come back green, and on a corpus whose
    /// sidecars are all unreadable that is the honest verdict.
    /// </remarks>
    private static List<string>? SmokeSet(
        string corpusRoot,
        string corpusName,
        string verb,
        TextWriter stderr)
    {
        var ids = new List<string>();

        foreach (CorpusEntry entry in CorpusScanner.Scan(corpusRoot).Entries)
        {
            if (!File.Exists(entry.SidecarPath))
            {
                continue;
            }

            if (CorpusMetaReader.Read(File.ReadAllText(entry.SidecarPath)) is { Meta: { Smoke: true } })
            {
                ids.Add(entry.DirectoryName);
            }
        }

        if (ids.Count > 0)
        {
            return ids;
        }

        stderr.WriteLine(
            verb + ": no entry in '" + corpusName + "' carries `smoke: true`, so FS-13 §4.1's smoke"
                + " set is empty and this gate measured nothing. Run `harness validate` first — an"
                + " unreadable sidecar is the commonest reason a set that should exist does not.");
        return null;
    }

    /// <summary>What a nightly's freeze handling concluded, for the verdict that follows it.</summary>
    /// <param name="Frozen">Whether the marker this run wrote says frozen.</param>
    /// <param name="Carried">
    /// Pairs a live freeze named that this run did not measure, and which therefore keep it.
    /// </param>
    private sealed record FreezeOutcome(bool Frozen, IReadOnlyList<MergeFreezeEntry> Carried);

    /// <summary>Writes everything the run leaves behind, in the order a reader would want it.</summary>
    /// <returns>What the freeze concluded, so the verdict can say it without recomputing it.</returns>
    private static FreezeOutcome Write(
        string repoRoot,
        HarnessConfig config,
        RunMode mode,
        GateResult gate,
        IReadOnlyDictionary<string, IReadOnlyList<ScoreFinding>> worst,
        bool failed,
        TextWriter stderr)
    {
        string directory = Path.Combine(
            RepoLocator.Absolute(repoRoot, config.Paths.Runs),
            Token(mode));

        // The live marker is read before anything is written, because on a nightly it is an INPUT:
        // §4.2 rule 3's freeze lifts "until the regression is fixed", and a pair this run did not
        // measure has not been fixed as far as this run can tell.
        MergeFreeze.Result current = mode == RunMode.Nightly ? MergeFreeze.Load(repoRoot) : new(null, []);
        MergeFreezeDocument live = current.Document ?? MergeFreeze.Clear;

        IReadOnlyList<MergeFreezeEntry> carried = mode == RunMode.Nightly
            ? Carried(live, gate)
            : [];

        bool frozen = mode == RunMode.Nightly && (gate.Failed || carried.Count > 0 || live.ConfidentialFiles > 0);

        HarnessReports.Write(
            Path.Combine(directory, GateFileName),
            HarnessReports.Render(Report(config, mode, gate, carried, frozen)));

        HarnessReports.Write(
            Path.Combine(directory, SummaryFileName),
            Markdown(Summary(mode, gate, carried, failed)));

        if (mode != RunMode.Nightly)
        {
            return new FreezeOutcome(Frozen: false, Carried: []);
        }

        // §4.2 rule 4's ratchet, written back into the committed file. The workflow commits it; this
        // verb only ever produces bytes, and a run that produced no movement writes nothing at all
        // so that a clean nightly leaves an empty diff rather than a re-serialised file.
        if (gate.BaselineMoved)
        {
            HarnessReports.Write(
                RepoLocator.Absolute(repoRoot, BandBaseline.RelativePath),
                BandBaseline.Render(gate.Baseline));
        }

        if (current.Document is null)
        {
            // Reported and not fatal: the run's verdict about the corpus stands whatever state the
            // marker was in, and refusing here would throw away a completed gate over a file the
            // gate does not depend on. The write below replaces it with a well-formed one.
            //
            // It DOES cost the carry-forward, and that is the honest consequence of an unreadable
            // marker rather than a second failure mode: a document nobody can parse names no pair to
            // carry, so this run's own verdict is all there is to write.
            foreach (string finding in current.Findings)
            {
                stderr.WriteLine("harness run --nightly: " + finding);
            }
        }

        MergeFreezeDocument marker = frozen
            ? Marker(gate, carried, live, live is { Frozen: true, Since: { } since } ? since : gate.AsOf)
            : MergeFreeze.Clear;

        HarnessReports.Write(
            RepoLocator.Absolute(repoRoot, MergeFreeze.RelativePath),
            MergeFreeze.Render(marker));

        string issue = Path.Combine(directory, IssueFileName);
        if (gate.Failed)
        {
            // Only a REGRESSION files an issue. A freeze held purely by a carried pair is a freeze
            // that was already filed on the night it was recorded, and re-filing it every night a
            // file goes unmeasured would bury the one issue somebody has to act on.
            HarnessReports.Write(issue, Markdown(Issue(gate, worst)));
        }
        else if (File.Exists(issue))
        {
            // Deleted, not left. This is the one document a run writes CONDITIONALLY, and the
            // nightly runs on a self-hosted runner whose workspace persists between runs — so last
            // night's issue body would still be sitting here after tonight's clean gate, and the
            // workflow files an issue from the file's presence. A clean run that re-filed yesterday's
            // regression would be worse than no issue at all: the regression it describes is gone.
            File.Delete(issue);
        }

        return new FreezeOutcome(frozen, carried);
    }

    /// <summary>
    /// The pairs a live freeze names that this run did not measure — FS-13 §4.2 rule 3's "until the
    /// regression is fixed", held to what a run can actually establish.
    /// </summary>
    /// <param name="live">The marker as this run found it.</param>
    /// <param name="gate">This run's verdict, whose rows are what it measured.</param>
    /// <returns>The carried pairs, ordinal, or empty when the marker holds no live freeze.</returns>
    /// <remarks>
    /// <para><strong>The gap this closes.</strong> A run's verdict is over the pairs in its own rows,
    /// and a nightly can complete with a file missing from them in four ordinary ways: its oracle
    /// has not been exported yet (<c>HRN002</c> at warn — the run stays GREEN), its render errored
    /// (the run goes red but produces no band), a step of FS-13 §3 threw over it and the scoring
    /// loop contained the throw, or it was still inside §3 when §3's per-file budget expired and the
    /// loop abandoned it (<c>HRN024</c>) — the last two exit 2, and both are RE-1432. Clearing the
    /// marker on any of them would
    /// let the file that froze <c>main</c> last night lift its own freeze by not being looked at.
    /// The last two arrive here needing no code of their own, which is the point of keying on what
    /// the gate MEASURED rather than on why anything else is absent: a pair with no row is carried
    /// however it came to have none.</para>
    /// <para><strong>Carried, not re-measured.</strong> Nothing here re-judges anything: a carried
    /// pair keeps exactly the state a previous run recorded, and it leaves the moment a run measures
    /// it and finds it clean. A pair the marker names that this run measured and passed is simply
    /// absent from the result — which is the lift, earned.</para>
    /// </remarks>
    internal static IReadOnlyList<MergeFreezeEntry> Carried(MergeFreezeDocument live, GateResult gate)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(gate);

        if (!live.Frozen)
        {
            return [];
        }

        var measured = new HashSet<string>(
            gate.Rows.Select(row => row.FileId + " " + row.Profile),
            StringComparer.Ordinal);

        return
        [
            .. live.Files
                .Where(entry => !measured.Contains(entry.FileId + " " + entry.Profile))
                .OrderBy(entry => entry.FileId, StringComparer.Ordinal)
                .ThenBy(entry => entry.Profile, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// FS-13 §4.2 rule 3's freeze marker for a run that regressed.
    /// </summary>
    /// <param name="gate">The verdict.</param>
    /// <param name="carried">
    /// Pairs a previous run froze on that this run did not measure (<see cref="Carried"/>). They keep
    /// the freeze exactly as they were recorded; nothing here re-judges them.
    /// </param>
    /// <param name="live">The marker as this run found it, whose confidential count is carried on.</param>
    /// <param name="since">
    /// The day the freeze began — the day an existing freeze started, or this run's. A freeze that
    /// re-dated itself every night would lose the one number that says how long main has been shut.
    /// </param>
    /// <returns>The marker.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    internal static MergeFreezeDocument Marker(
        GateResult gate,
        IReadOnlyList<MergeFreezeEntry> carried,
        MergeFreezeDocument live,
        DateOnly since)
    {
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(carried);
        ArgumentNullException.ThrowIfNull(live);

        // A pair can be both: carried in from a marker AND regressed again this run. Deduplicated on
        // the key rather than on the record, so the list is one row per pair however it got there.
        IReadOnlyList<MergeFreezeEntry> files =
        [
            .. Public(gate.Regressions)
                .Select(row => new MergeFreezeEntry(row.FileId, row.Profile))
                .Concat(carried)
                .DistinctBy(entry => entry.FileId + " " + entry.Profile, StringComparer.Ordinal)
                .OrderBy(entry => entry.FileId, StringComparer.Ordinal)
                .ThenBy(entry => entry.Profile, StringComparer.Ordinal),
        ];

        return new MergeFreezeDocument(
            MergeFreeze.SupportedVersion,
            Frozen: true,
            Since: since,
            Reason: Reason(gate, carried, live),

            // Carried whole. §1.6 records no id behind this number, so nothing can establish that
            // the files it counts were fixed — see MergeFreezeDocument.ConfidentialFiles.
            Files: files,
            ConfidentialFiles: Math.Max(
                gate.Regressions.Count - Public(gate.Regressions).Count,
                live.Frozen ? live.ConfidentialFiles : 0));
    }

    /// <summary>The freeze marker's one-line reason.</summary>
    private static string Reason(
        GateResult gate,
        IReadOnlyList<MergeFreezeEntry> carried,
        MergeFreezeDocument live)
    {
        var clauses = new List<string>();
        if (gate.Regressions.Count > 0)
        {
            clauses.Add(Count(gate.Regressions.Count, "band regression", "band regressions"));
        }

        if (carried.Count > 0)
        {
            clauses.Add(
                Count(carried.Count, "frozen pair", "frozen pairs") + " this run did not measure");
        }

        int confidential = live.Frozen ? live.ConfidentialFiles : 0;
        if (gate.Regressions.Count == 0 && carried.Count == 0 && confidential > 0)
        {
            clauses.Add(
                Count(confidential, "confidential-tier regression", "confidential-tier regressions")
                    + " a run cannot re-measure");
        }

        return string.Join(" and ", clauses) + " in the nightly corpus run of "
            + gate.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " (FS-13 §4.2 rule 3).";
    }

    /// <summary>FS-13 §4's machine-readable gate verdict.</summary>
    /// <param name="config">The run's pins — the rubric version and the profiles it measured.</param>
    /// <param name="mode">Which of §4's two gates ran.</param>
    /// <param name="gate">The verdict.</param>
    /// <param name="carried">Pairs a live freeze names that this run did not measure.</param>
    /// <param name="frozen">Whether this run left §4.2's merge freeze in place.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    internal static GateReport Report(
        HarnessConfig config,
        RunMode mode,
        GateResult gate,
        IReadOnlyList<MergeFreezeEntry> carried,
        bool frozen) =>
        new(
            HarnessReports.SchemaVersion,
            Token(mode),
            config.Rubric.Version,
            gate.AsOf,
            config.FontProfiles,
            gate.Rows.Count,
            gate.Regressions.Count,
            gate.WaivedRegressions.Count,
            gate.Improvements.Count,
            gate.Introduced.Count,
            gate.RubricChanged.Count,
            gate.Rows.Count - Public(gate.Rows).Count,
            gate.Regressions.Count - Public(gate.Regressions).Count,
            carried.Count,
            frozen,
            [.. Public(gate.Rows).Select(row => new GateReportRow(
                row.FileId,
                row.Profile,
                row.Band.ToString(),
                row.Criticals,
                row.BaselineBand?.ToString(),
                row.BaselineCriticals,
                row.BaselineRubricVersion,
                row.Movement.ToString(),
                row.Waived))]);

    /// <summary>
    /// The public-tier subset of a row list.
    /// </summary>
    /// <remarks>
    /// FS-13 §1.6: a confidential file never appears in a public log, artefact or scoreboard row, and
    /// every document this verb writes is one of those — the gate report is uploaded, the summary is
    /// printed into a job page, the issue is filed on a repository that goes public at M2 and the
    /// freeze marker is committed. Aggregates may carry the tier as counts, so every one of those
    /// documents carries the count beside the public rows. <see cref="ConfidentialIsolation"/> is the
    /// backstop and not the mechanism: it refuses a write that got this wrong, which is what makes a
    /// mistake here a stopped run rather than an artefact nobody can recall.
    /// </remarks>
    private static IReadOnlyList<GateRow> Public(IReadOnlyList<GateRow> rows) =>
        [.. rows.Where(row => !ConfidentialIsolation.IsConfidentialId(row.FileId))];

    /// <summary>The verdict on stdout.</summary>
    /// <remarks>
    /// <para><paramref name="carried"/> and <paramref name="notMeasured"/> are two different
    /// unmeasured, and the verdict keeps them apart. A carried pair is one a PREVIOUS run froze and
    /// this one did not look at, so it keeps a freeze it already had; a not-measured pair is one
    /// THIS run met and could not measure, which freezes nothing on its own — FS-13 §4.2 rule 3's
    /// freeze is for a regression, and a file with no band has not regressed. A pair can be both,
    /// and then it is named twice, under the two things that are true of it.</para>
    /// <para><paramref name="silent"/> is a third, and it is about a PROFILE rather than a pair:
    /// one leg produced no band at all, which is what a font-profile lock failing under one profile
    /// looks like from here. It cannot be read off the two lists above — the leg refused before it
    /// met a file, so it names neither a measured pair nor an unmeasured one — and without it the
    /// first line's "N bands compared" is the whole story a reader gets for a run that scored one
    /// profile of two.</para>
    /// </remarks>
    private static List<string> Verdict(
        string verb,
        string corpusName,
        HarnessConfig config,
        GateResult gate,
        IReadOnlyList<MergeFreezeEntry> carried,
        IReadOnlyList<MergeFreezeEntry> notMeasured,
        IReadOnlyList<string> silent,
        bool frozen,
        RunMode mode,
        IRunClock clock)
    {
        List<string> lines =
        [
            corpusName + ": " + Count(gate.Rows.Count, "band", "bands") + " compared against "
                + BandBaseline.RelativePath + " under " + string.Join(" + ", config.FontProfiles)
                + " (FS-13 §" + (mode == RunMode.Nightly ? "4.2" : "4.1") + ").",
        ];

        foreach (GateRow row in Public(gate.Regressions))
        {
            lines.Add(
                "  REGRESSION " + row.FileId + " (" + row.Profile + "): baseline "
                    + NightlyGate.Describe(row.BaselineBand!.Value, row.BaselineCriticals!.Value)
                    + ", measured " + NightlyGate.Describe(row.Band, row.Criticals));
        }

        foreach (GateRow row in Public(gate.WaivedRegressions))
        {
            lines.Add(
                "  waived " + row.FileId + " (" + row.Profile + "): baseline "
                    + NightlyGate.Describe(row.BaselineBand!.Value, row.BaselineCriticals!.Value)
                    + ", measured " + NightlyGate.Describe(row.Band, row.Criticals));
        }

        int confidential = gate.Regressions.Count - Public(gate.Regressions).Count;
        if (confidential > 0)
        {
            // A count and never a row: FS-13 §1.6. The ids are on stderr, which §1.6's own OPEN-15
            // exempts, because a confidential regression nobody may name is one nobody could fix.
            lines.Add(
                "  " + Count(confidential, "regression", "regressions")
                    + " on the confidential tier — counted here, named only on stderr (FS-13 §1.6).");
        }

        lines.Add(
            "improved " + gate.Improvements.Count.ToString(CultureInfo.InvariantCulture)
                + ", unchanged "
                + (gate.Rows.Count
                    - gate.Improvements.Count
                    - gate.Introduced.Count
                    - gate.RubricChanged.Count
                    - gate.Regressions.Count
                    - gate.WaivedRegressions.Count).ToString(CultureInfo.InvariantCulture)
                + ", new to the baseline " + gate.Introduced.Count.ToString(CultureInfo.InvariantCulture)
                + ", re-opened by a rubric change "
                + gate.RubricChanged.Count.ToString(CultureInfo.InvariantCulture) + ".");

        if (gate.RubricChanged.Count > 0)
        {
            lines.Add(
                "  a band recorded under another rubric version is not comparable, so FS-13 §4.2"
                    + " rule 2's key treats it as no baseline at all — those rows are recorded"
                    + " afresh and none of them is a regression.");
        }

        if (carried.Count > 0)
        {
            // The whole of the carry-forward, said on stdout where a reader of a GREEN nightly will
            // see it: a run whose only anomaly is a missing oracle exits 0, and without this line
            // the freeze it kept would be visible only in a committed diff nobody opened.
            lines.Add(
                "  " + Count(carried.Count, "pair", "pairs") + " the freeze names went unmeasured"
                    + " this run and keep it: "
                    + string.Join(", ", carried.Select(entry => entry.Display))
                    + ". FS-13 §4.2 rule 3 lifts a freeze when the regression is FIXED, and a pair"
                    + " nobody looked at has not been.");
        }

        if (notMeasured.Count > 0)
        {
            // On stdout beside the bands, because the count on the first line of this verdict is the
            // count of what was compared and a reader has no way to tell a corpus of N from a corpus
            // of N+1 that lost one. The stack, or the budget line, is on stderr where the leg
            // printed it; this is the verdict saying which pairs the verdict is not about.
            //
            // Not filtered to the public tier and not counted like a regression: the nightly reads
            // `TierRoots.PublicOnly`, so a confidential id cannot reach here, and
            // `ConfidentialIsolation.WriteLines` refuses the write rather than trusting that
            // sentence — the same arrangement the carried block above is written under.
            lines.Add(
                "  " + Count(notMeasured.Count, "pair", "pairs") + " could not be measured — FS-13"
                    + " §3 threw, or the file was still inside it when §3's budget expired — and "
                    + (notMeasured.Count == 1 ? "has" : "have") + " no band: "
                    + string.Join(", ", notMeasured.Select(entry => entry.Display))
                    + ". They are not in the counts above, they freeze nothing on their own — a file"
                    + " with no band has not regressed — and this run exits "
                    + Program.ExitInfrastructure.ToString(CultureInfo.InvariantCulture)
                    + " because it did not gate them.");
        }

        if (silent.Count > 0)
        {
            // The disclosure the narrowed early return above made necessary. A leg that scored
            // nothing used to stop the whole run before anything was written; it no longer does,
            // because a leg can now exit 2 having measured most of the corpus — so the case where a
            // leg measured NONE of it has to be reported rather than inferred from a count nobody
            // can compare against an expected one.
            lines.Add(
                "  " + Count(silent.Count, "profile", "profiles") + " produced no band at all: "
                    + string.Join(", ", silent)
                    + ". The counts above are a gate over the profiles that did score and not over "
                    + corpusName + ", and every pair under "
                    + (silent.Count == 1 ? "the one that did not" : "those that did not")
                    + " is unmeasured"

                    // The carry-forward is §4.2's and the smoke gate has none: `Write` returns
                    // before it under any other mode. A fixed clause here would be false of every
                    // smoke run that met this line.
                    + (mode == RunMode.Nightly
                        ? " — carried forward under FS-13 §4.2 rule 4, never ratcheted, and unable"
                            + " to lift a freeze"
                        : string.Empty)
                    // "the reason" and not "the refusal": `silent` is collected on a leg that
                    // produced no ROW, which a leg whose every entry errored also does — and
                    // that one refused nothing, it wrote a pile of HRN005 and exited 1. The
                    // stream is right under either name; only the noun was too narrow.
                    + ". The reason is on stderr, above this verdict.");
        }

        if (mode == RunMode.Nightly)
        {
            lines.Add(
                frozen
                    ? "merge freeze: ON — " + MergeFreeze.RelativePath + " records "
                        + Count(gate.Regressions.Count, "regression", "regressions")
                        + (carried.Count == 0
                            ? "."
                            : " and " + Count(carried.Count, "carried pair", "carried pairs") + ".")
                    : "merge freeze: off.");
        }
        else
        {
            lines.Add(
                "budget: " + RunBudget.Spell(clock.Elapsed) + " of "
                    + RunBudget.Spell(RunBudget.Smoke) + " (FS-13 §4.1).");
        }

        return lines;
    }

    /// <summary>The job-summary markdown.</summary>
    private static List<string> Summary(
        RunMode mode,
        GateResult gate,
        IReadOnlyList<MergeFreezeEntry> carried,
        bool failed)
    {
        List<string> lines =
        [
            "## Corpus " + Token(mode) + " gate",
            string.Empty,
            "- verdict: **" + (failed ? "FAIL" : "pass") + "**",
            "- bands compared: " + gate.Rows.Count.ToString(CultureInfo.InvariantCulture)
                + " (" + (gate.Rows.Count - Public(gate.Rows).Count).ToString(CultureInfo.InvariantCulture)
                + " confidential, counted only)",
            "- regressions: " + gate.Regressions.Count.ToString(CultureInfo.InvariantCulture)
                + " (" + gate.WaivedRegressions.Count.ToString(CultureInfo.InvariantCulture) + " waived)",
            "- improvements: " + gate.Improvements.Count.ToString(CultureInfo.InvariantCulture),
            "- new to the baseline: " + gate.Introduced.Count.ToString(CultureInfo.InvariantCulture),
            "- re-opened by a rubric change: "
                + gate.RubricChanged.Count.ToString(CultureInfo.InvariantCulture),
        ];

        if (carried.Count > 0)
        {
            lines.Add(
                "- **holding the freeze but not measured this run: "
                    + carried.Count.ToString(CultureInfo.InvariantCulture) + "** — "
                    + string.Join(", ", carried.Select(entry => entry.Display)));
        }

        if (Public(gate.Regressions).Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("| file | profile | baseline | measured |");
            lines.Add("|---|---|---|---|");
            foreach (GateRow row in Public(gate.Regressions))
            {
                lines.Add(
                    "| " + row.FileId + " | " + row.Profile + " | "
                        + NightlyGate.Describe(row.BaselineBand!.Value, row.BaselineCriticals!.Value)
                        + " | " + NightlyGate.Describe(row.Band, row.Criticals) + " |");
            }
        }

        return lines;
    }

    /// <summary>FS-13 §4.2 rule 3's issue body: the regressions, with their <c>worstFindings</c>.</summary>
    /// <param name="gate">The verdict.</param>
    /// <param name="worst">Each measured pair's up-to-ten worst findings, keyed <c>id profile</c>.</param>
    /// <returns>The body, one line per element.</returns>
    internal static List<string> Issue(
        GateResult gate,
        IReadOnlyDictionary<string, IReadOnlyList<ScoreFinding>> worst)
    {
        List<string> lines =
        [
            "The nightly corpus run of "
                + gate.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " recorded "
                + Count(gate.Regressions.Count, "band regression", "band regressions")
                + ". FS-13 §4.2 rule 3 freezes merges to main until each is fixed, the baseline is"
                + " re-approved through an oracle re-baseline (§2.4), or a waiver is recorded in "
                + RegressionWaivers.RelativePath + ".",
            string.Empty,
            "The freeze state is " + MergeFreeze.RelativePath + "; "
                + ".github/workflows/build.yml fails while it is on.",
        ];

        foreach (GateRow row in Public(gate.Regressions))
        {
            lines.Add(string.Empty);
            lines.Add("### " + row.FileId + " — " + row.Profile);
            lines.Add(string.Empty);
            lines.Add(
                "baseline " + NightlyGate.Describe(row.BaselineBand!.Value, row.BaselineCriticals!.Value)
                    + ", measured " + NightlyGate.Describe(row.Band, row.Criticals) + ".");

            IReadOnlyList<ScoreFinding> findings =
                worst.TryGetValue(row.FileId + " " + row.Profile, out IReadOnlyList<ScoreFinding>? recorded)
                    ? recorded
                    : [];

            if (findings.Count == 0)
            {
                lines.Add(string.Empty);
                lines.Add("No finding was recorded for this file — see its `score.json` in the run artefact.");
                continue;
            }

            lines.Add(string.Empty);
            lines.Add("| severity | code | page | detail |");
            lines.Add("|---|---|---|---|");
            foreach (ScoreFinding finding in findings)
            {
                lines.Add(
                    "| " + finding.Severity.ToString() + " | `" + finding.Code + "` | "
                        + (finding.Page?.ToString(CultureInfo.InvariantCulture) ?? "—") + " | "
                        + finding.Detail.Replace("|", "\\|", StringComparison.Ordinal) + " |");
            }
        }

        int confidential = gate.Regressions.Count - Public(gate.Regressions).Count;
        if (confidential > 0)
        {
            lines.Add(string.Empty);
            lines.Add(
                "A further " + Count(confidential, "regression", "regressions")
                    + " is on the confidential tier and is not named here (FS-13 §1.6); it holds the"
                    + " freeze too, and its ids are in the run's stderr on the registered"
                    + " confidential store (docs/ops/confidential-store.md).");
        }

        return lines;
    }

    private static string Markdown(IReadOnlyList<string> lines)
    {
        var text = new StringBuilder();
        foreach (string line in lines)
        {
            text.Append(line).Append('\n');
        }

        return text.ToString();
    }

    private static string Count(int value, string singular, string plural) =>
        value.ToString(CultureInfo.InvariantCulture) + " " + (value == 1 ? singular : plural);

    private static int Refuse(string verb, IReadOnlyList<string> findings, TextWriter stderr)
    {
        foreach (string finding in findings)
        {
            stderr.WriteLine(verb + ": " + finding);
        }

        return Program.ExitInfrastructure;
    }
}
