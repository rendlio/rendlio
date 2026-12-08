using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>harness competitors [--name &lt;n&gt;]</c>: FS-13 §6's benchmark runs.
/// </summary>
/// <remarks>
/// <para><strong>Steps 2–6 are not re-implemented here; they are not even reached from here.</strong>
/// FS-13 §6 rule 1 says a competitor run is the same corpus, the same oracle and the same pipeline,
/// and that "only step 1 changes". So this verb resolves a pin, builds the adapter for it, checks
/// its version, and then hands the whole run to <see cref="ScoreRun"/> with that adapter's factory
/// in the place the Rendlio Sheets CLI adapter's would otherwise occupy — a factory rather than an
/// instance because §3 step 1's render decisions are per corpus file and construction is the only
/// channel that reaches an adapter (see <see cref="Adapters"/>). Everything a competitor run does
/// after step 1 is literally the code <c>harness score</c> runs — including the rubric-signature
/// gate, which is checked inside that call and before anything is rendered, because a competitor
/// result over a corpus file is a fidelity result exactly as an engine one is.</para>
/// <para><strong>The profile is not an option.</strong> FS-13 §6 rule 5 fixes it: competitor runs
/// use the <c>ms-fonts</c> profile machine configuration. §7's row for this verb carries
/// <c>--name</c> and nothing else, so there is no <c>--profile</c> to disagree with it, and adding
/// one would be an edit to that table.</para>
/// <para><strong>No competitor adapter is built, and that is the design rather than a gap.</strong>
/// <see cref="Adapters"/> is empty. Writing an implementation of
/// <see cref="ICompetitorAdapter"/> means obtaining a competitor build, which
/// <c>docs/DEVELOPMENT.md</c> §5 makes an operator step — and which cannot be taken at all
/// before FS-13 OPEN-6's legal review has decided the candidate list. So on this repository the
/// verb's whole answer is a refusal that names why, which is the intended answer and is what its
/// tests assert. The seam, the manifest, the drift check and the refusals are what is built; the
/// procedure for the internal run is <c>README.md</c> §11.</para>
/// <para><strong>The publication fence is mechanical.</strong> FS-13 §6.4 lets an uncleared
/// competitor be run internally and never published. While <c>tools/competitors.lock.json</c> pins
/// nothing, nothing can be run either — so no competitor figure can exist to be published by
/// accident, and the fence does not rest on anybody remembering it. What lifts it is a pin, and a
/// pin carries a <c>licenceRef</c> into <c>legal/benchmark-clearance.md</c>.</para>
/// </remarks>
internal static class CompetitorRun
{
    /// <summary>The FS-13 §2.5 profile FS-13 §6 rule 5 fixes competitor runs to.</summary>
    internal const string Profile = "ms-fonts";

    /// <summary>The verb's own options, as FS-13 §7 writes them.</summary>
    /// <param name="Name">The competitor named by <c>--name</c>, or null for every pinned one.</param>
    internal sealed record Options(string? Name);

    /// <summary>
    /// Every competitor adapter this build can construct, by the <c>name</c> its pin carries.
    /// </summary>
    /// <remarks>
    /// <para><strong>Empty, deliberately, and a row here is not an ordinary code change.</strong> An
    /// adapter drives a competitor product; obtaining one, installing it or accepting its licence is
    /// forbidden to everything that works in this tree (<c>docs/DEVELOPMENT.md</c> §5) and is
    /// gated on FS-13 OPEN-6 besides. The dictionary exists so that the shape of "resolve a pin to
    /// an adapter" is written down and testable rather than deferred — a run that met a pinned
    /// competitor with no adapter has to say so, and it can only say so if there is somewhere for
    /// the adapter to have been.</para>
    /// <para><strong>Two arguments, because an adapter is built twice over.</strong> A pin says
    /// which build; <see cref="CandidateRenderOptions"/> says what FS-13 §3 step 1 decided for the
    /// corpus file about to be rendered — the culture from that entry's <c>meta.yaml</c>, the
    /// reference date from the config, the font profile and its directory — and §6.2's three members
    /// carry a workbook and an output path and nothing else, so construction is the only channel
    /// there is. The render options are <see langword="null"/> for exactly one call: the start-up
    /// probe in <see cref="ResolveAsync"/>, which happens before any corpus file is in hand and asks
    /// the instance only for <see cref="ICandidateAdapter.Name"/>,
    /// <see cref="ICandidateAdapter.Version"/> and
    /// <see cref="ICompetitorAdapter.ReportedVersionAsync"/>. Every other call carries a file's
    /// options, and the adapter it returns is asked to convert.</para>
    /// <para><strong>Why the seam is not narrowed to the pin instead.</strong> A competitor told
    /// only which build it is would render every file under whatever locale its container defaults
    /// to, while the engine's leg rendered each under its sidecar's — every date and separator in a
    /// <c>de-DE</c> entry would differ from the oracle, RUBRIC would score real text findings, and
    /// the scoreboard would report a gap that is an artefact of the harness. Its
    /// <see cref="ICandidateAdapter.CacheIdentity"/> could not be written either: that key is
    /// required to fold in every option, and an option left out is two different renders sharing one
    /// entry. What a product cannot honour is a comparability limit its adapter's own record must
    /// state; making sure it was told is this seam's job.</para>
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter>> Adapters =
        new Dictionary<string, Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter>>(StringComparer.Ordinal);

    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="corpus">
    /// How to resolve the corpus this run works over — its root and the name output gives it — or
    /// null when there is no tree there, having said so. A resolver rather than a resolved pair so
    /// that the pin manifest is read first: see <c>Program.Competitors</c>.
    /// </param>
    /// <param name="options">The verb's options.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <param name="adapters">
    /// How to build the adapter for one pin and one file's render options — null render options for
    /// the start-up probe, as <see cref="Adapters"/> describes — or null for <see cref="Adapters"/>
    /// itself. A parameter so a suite can drive the whole verb with a fake, which is the only way
    /// this path can be exercised at all and the only way it ever should be here.
    /// </param>
    /// <param name="ct">Cancellation, threaded into every leg.</param>
    /// <returns>The FS-13 §4.2 exit code.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    internal static async Task<int> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        Func<(string Root, string Name)?> corpus,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter?>? adapters = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        CompetitorLockReader.Result read = CompetitorLockReader.Load(repoRoot);
        if (read.Lock is not { } manifest)
        {
            foreach (string finding in read.Findings)
            {
                stderr.WriteLine("harness competitors: " + finding);
            }

            return Program.ExitInfrastructure;
        }

        if (Select(manifest, options.Name, stderr) is not { } pins)
        {
            return Program.ExitInfrastructure;
        }

        // Every adapter is resolved and every version checked BEFORE any of them scores anything.
        // A sweep that rendered one competitor's corpus and then discovered it could not build the
        // next one's adapter would have written half a benchmark into runs/, and the half that
        // exists is the half a scoreboard would read.
        if (!await ResolveAsync(pins, adapters, stderr, ct).ConfigureAwait(false))
        {
            return Program.ExitInfrastructure;
        }

        if (corpus() is not { } tree)
        {
            return Program.ExitInfrastructure;
        }

        int worst = Program.ExitPass;
        foreach (CompetitorPin pin in pins)
        {
            ct.ThrowIfCancellationRequested();

            // Named before the leg runs, so the lines ScoreRun writes under it are attributable. It
            // is also the only thing that tells two legs' run directories apart: FS-13 §1.2 keys
            // runs/ on the version alone, which was written when one engine could produce a
            // candidate — FS-13 OPEN-28 carries the question and this line is its mitigation.
            //
            // It is an echo of what was asked for, not a verdict, so writing it ahead of a leg that
            // then refuses does not breach the rule the other verbs keep: a run that judged nothing
            // writes no BAND, and this line carries none. A sweep that selected no leg at all —
            // which is what this repository's manifest produces — writes nothing here.
            ConfidentialIsolation.WriteLines(
                stdout,
                [pin.Name + " " + pin.Version + " (" + CompetitorLockReader.Token(pin.Distribution) + " "
                    + pin.Artefact + ")"]);

            // One adapter per corpus file, built with that file's FS-13 §3 step 1 decisions — see
            // `Adapters`. ScoreRun asks for it at exactly the point those decisions are known, which
            // is why the seam it hands them to is a factory and not an instance.
            ScoreRun.Outcome leg = await ScoreRun
                .ExecuteAsync(
                    repoRoot,
                    config,

                    // The public tier and no store, on every machine: FS-13 §6.4 publishes what a
                    // benchmark run produces, and §1.6 keeps confidential files out of the
                    // scoreboard entirely.
                    TierRoots.PublicOnly(repoRoot, config, tree.Root, tree.Name),
                    IsolationPolicy.Public,
                    new ScoreRun.Options(Profile, Ids: null),
                    stdout,
                    stderr,
                    render => PerFile(pin, render, adapters),

                    // FS-13 §3's per-file budget, not overridden: §6 rule 1 makes a competitor run
                    // this run with a different step 1, and a sweep that waited longer for a
                    // competitor than for the engine would be measuring its own patience.
                    ct: ct)
                .ConfigureAwait(false);

            // The highest code wins. FS-13 §4.2 does not order its three, and this is the repo's own
            // rule — a run that looked at nothing must never report that nothing is wrong — applied
            // to a sweep rather than to one file: a leg that exited 2 produced no verdict at all, so
            // a sweep reporting 1 over it would be describing a partial benchmark as a complete one.
            // Every leg's own verdict is on stdout either way.
            worst = Math.Max(worst, leg.ExitCode);
        }

        return worst;
    }

    /// <summary>The pins this run works over: the one <c>--name</c> named, or every pinned one.</summary>
    /// <returns>The pins in the manifest's order, or null when the run may not proceed.</returns>
    private static IReadOnlyList<CompetitorPin>? Select(
        CompetitorLock manifest,
        string? name,
        TextWriter stderr)
    {
        if (name is null)
        {
            if (manifest.Competitors.Count > 0)
            {
                return manifest.Competitors;
            }

            // Not "nothing was wrong": nothing was benchmarked. FS-13 OPEN-6 is why the list is
            // empty, and an operator who reads this has been told the truth about what would have to
            // happen for the verb to do anything.
            stderr.WriteLine(
                "harness competitors: " + CompetitorLockReader.RelativePath + " pins no competitor, so"
                    + " there is nothing to run. FS-13 OPEN-6 — the candidate list and each licence's"
                    + " benchmark-publication terms — is legal review (URS COR-30 / GOV-03), and its"
                    + " output is legal/benchmark-clearance.md.");
            return null;
        }

        if (manifest.Find(name) is { } pin)
        {
            return [pin];
        }

        // FS-13 §6.3's pin is what makes a benchmark reproducible: it fixes the version and the
        // artefact a figure was measured from. Running a competitor this file does not pin would
        // produce a number nobody could attribute to a build, which is worse than no number.
        stderr.WriteLine(
            "harness competitors: " + CompetitorLockReader.RelativePath + " pins no competitor called '"
                + name + "'. FS-13 §6.3 pins the version and the artefact every benchmark figure is"
                + " measured from; an unpinned run measures a build nobody can name."
                + (manifest.Competitors.Count == 0
                    ? " This file pins none at all."
                    : " Pinned: " + string.Join(", ", manifest.Competitors.Select(row => row.Name)) + "."));
        return null;
    }

    /// <summary>
    /// Builds every selected pin's adapter once, before any of them renders anything, and checks its
    /// identity and the version it reports (FS-13 §6 rule 3).
    /// </summary>
    /// <remarks>
    /// The instance built here is the start-up probe and is not the one that converts: no corpus
    /// file is in hand yet, so it is constructed from the pin alone (null render options) and asked
    /// only what it is and what version answered. The adapters that render are built per file, in
    /// <see cref="PerFile"/>, from the same factory.
    /// </remarks>
    /// <returns>Whether every selected pin may run.</returns>
    private static async Task<bool> ResolveAsync(
        IReadOnlyList<CompetitorPin> pins,
        Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter?>? adapters,
        TextWriter stderr,
        CancellationToken ct)
    {
        foreach (CompetitorPin pin in pins)
        {
            ct.ThrowIfCancellationRequested();

            ICompetitorAdapter? adapter = Build(pin, render: null, adapters);
            if (adapter is null)
            {
                stderr.WriteLine(
                    "harness competitors: '" + pin.Name + "' is pinned but this build has no adapter"
                        + " for it. An adapter drives a competitor product, and obtaining one is an"
                        + " operator step (docs/DEVELOPMENT.md §5) — see"
                        + " tests/Rendlio.Harness.Cli/README.md §11.");
                return false;
            }

            // Both halves of the identity, because both are recorded. FS-13 §6 rule 3 files a
            // competitor's figures under its pin — the name `score.json` carries as `engine.name`,
            // and the version it carries as `engine.version`, which is `Version` and not what the
            // build reported. An adapter that is not its pin's would attribute a measurement to
            // something nobody pinned, and neither the document nor the scoreboard could tell.
            // Checked rather than trusted: nothing in the type system ties an adapter to the row it
            // was built from.
            if (!Identifies(adapter, pin))
            {
                stderr.WriteLine(
                    "harness competitors: the adapter for the pin '" + pin.Name + " " + pin.Version
                        + "' identifies itself as '" + adapter.Name + " " + adapter.Version
                        + "'. A competitor's figures are filed under its pin (FS-13 §6 rule 3), so an"
                        + " adapter that is not its pin's would attribute the result to a build"
                        + " nobody pinned.");
                return false;
            }

            // FS-13 §6 rule 3, at start-up: before this competitor renders anything, and before the
            // next one's adapter is even built. HRN009 is warn — the build is measurable, it is just
            // not the build the manifest says was asked for — so the run goes on, and score.json
            // will carry the PIN rather than what answered here.
            string reported = await adapter.ReportedVersionAsync(ct).ConfigureAwait(false);
            if (!string.Equals(reported, pin.Version, StringComparison.Ordinal))
            {
                stderr.WriteLine(Hrn.CompetitorDrift(pin.Name, pin.Version, reported).Line);
            }
        }

        return true;
    }

    /// <summary>
    /// The adapter that renders one corpus file: this pin's, built with FS-13 §3 step 1's decisions
    /// for that file.
    /// </summary>
    /// <remarks>
    /// <para>The identity is re-checked rather than assumed. <see cref="ResolveAsync"/> checked the
    /// probe, and every later construction is a fresh instance from the same factory — so a factory
    /// that answered the probe and then handed back something else, or nothing, would file this
    /// file's figure under a build nobody pinned or drop into a run directory named after another
    /// version. Both are the same fault and neither can be reported here: the seam
    /// <see cref="ScoreRun"/> asks through returns an adapter, not a refusal, and the refusal point
    /// for this run is behind us. It is a fault in this assembly's own factory rather than anything
    /// an operator typed, so it throws, and <c>Program.Run</c>'s catch-all turns it into the FS-13
    /// §4.2 infrastructure exit it would have been.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The factory did not build this pin's adapter.</exception>
    private static ICandidateAdapter PerFile(
        CompetitorPin pin,
        CandidateRenderOptions render,
        Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter?>? adapters)
    {
        ICompetitorAdapter? adapter = Build(pin, render, adapters);

        return adapter is not null && Identifies(adapter, pin)
            ? adapter
            : throw new InvalidOperationException(
                "The adapter factory for the pin '" + pin.Name + " " + pin.Version + "' answered the"
                    + " start-up probe and then built "
                    + (adapter is null
                        ? "nothing"
                        : "'" + adapter.Name + " " + adapter.Version + "'")
                    + " for a corpus file. An adapter is constructed per file so that it can be given"
                    + " that file's render decisions (FS-13 §3 step 1), not so that it can be a"
                    + " different build between them.");
    }

    /// <summary>Whether an adapter is the one its pin names, in both halves of the identity.</summary>
    private static bool Identifies(ICompetitorAdapter adapter, CompetitorPin pin) =>
        string.Equals(adapter.Name, pin.Name, StringComparison.Ordinal)
            && string.Equals(adapter.Version, pin.Version, StringComparison.Ordinal);

    /// <summary>
    /// This pin's adapter for the given render options — null render options for the start-up probe
    /// — or null when this build has no adapter for it.
    /// </summary>
    private static ICompetitorAdapter? Build(
        CompetitorPin pin,
        CandidateRenderOptions? render,
        Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter?>? adapters)
    {
        if (adapters is not null)
        {
            return adapters(pin, render);
        }

        return Adapters.TryGetValue(pin.Name, out Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter>? factory)
            ? factory(pin, render)
            : null;
    }
}
