namespace Rendlio.Harness.Cli;

/// <summary>
/// Where each corpus tier's three trees live — FS-13 §1.2's paths for the public tier, and the
/// registered store's for the confidential one.
/// </summary>
/// <param name="Corpus">
/// The checkout's corpus root: <c>paths.corpus</c>, or whatever <c>--corpus</c> named. Both of
/// §1.2's tier directories are read under it, unchanged — <c>--corpus</c> overrides the PUBLIC root
/// and nothing else, because the store is a pin and not something a command line may re-point.
/// </param>
/// <param name="CorpusName">That root, named the way a diagnostic names it.</param>
/// <param name="Oracle">The public oracle root — <c>paths.oracle</c>.</param>
/// <param name="Runs">The public run root — <c>paths.runs</c>.</param>
/// <param name="Store">The registered store in confidential mode, or null.</param>
/// <remarks>
/// <para><strong>One resolver, shared by every verb.</strong> Each verb used to compose
/// <c>RepoLocator.Absolute(repoRoot, config.Paths.X)</c> for itself, which was harmless while there
/// was one root per tree and is not harmless now: an entry's oracle and its run directory are
/// decided by which root the entry came from, and a verb that resolved that for itself would be one
/// more place for the two roots to be crossed. So the composition is here and the verbs ask
/// <see cref="OracleFor"/> and <see cref="RunsFor"/>.</para>
/// <para><strong>The confidential trees hang off the store and nothing else.</strong> There is no
/// <c>paths.oracleConfidential</c> and no <c>paths.runsConfidential</c>: FS-13 <c>OPEN-16</c> weighed
/// a second pin against a second tree keyed the same way inside the confidential storage and this
/// takes the second, because the store root is then the one pin every confidential tree hangs off —
/// one value to move when the store moves, and no way for two pins to disagree about which machine
/// they describe.</para>
/// </remarks>
internal sealed record TierRoots(
    string Corpus,
    string CorpusName,
    string Oracle,
    string Runs,
    ConfidentialStore? Store)
{
    /// <summary>The folder that <see cref="Corpus"/> lies in, and beside it what is said about it as a whole.</summary>
    internal string Data => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Corpus)) ?? Corpus;

    /// <summary>The store's corpus root, or null in public mode.</summary>
    internal string? StoreCorpus => Store?.Corpus;

    /// <summary>Whether there is a corpus tree to read at all.</summary>
    /// <value>
    /// <see langword="true"/> when either root is there. In public mode that is the checkout's root
    /// and nothing else, which is the question every verb asked before the store existed; on the
    /// registered machine a run with a store and no checkout mirror is a legitimate run, because the
    /// confidential tier does not live in a checkout and never did.
    /// </value>
    internal bool Exists =>
        Directory.Exists(Corpus) || (StoreCorpus is not null && Directory.Exists(StoreCorpus));

    /// <summary>
    /// The store's corpus root as a diagnostic names it, or null in public mode. Forward-slashed and
    /// absolute: the store is outside every repository by construction, so there is no repo-relative
    /// form of it to prefer.
    /// </summary>
    internal string? StoreCorpusName => StoreCorpus?.Replace('\\', '/');

    /// <summary>
    /// The store's run root as a diagnostic names it, or null in public mode. Forward-slashed and
    /// absolute for <see cref="StoreCorpusName"/>'s reason, and here for its own: a refusal from a
    /// verb that walked BOTH run trees is a claim about what was searched, so both are nameable.
    /// </summary>
    internal string? StoreRunsName => Store?.Runs.Replace('\\', '/');

    /// <summary>
    /// The store's oracle root as a diagnostic names it, or null in public mode. The third of the
    /// same family and for the same reason: a header that says where a queue is written is a claim
    /// about what was written, and a run that queued into both trees has both to name.
    /// </summary>
    internal string? StoreOracleName => Store?.Oracle.Replace('\\', '/');

    /// <summary>Scans both roots.</summary>
    /// <returns>Every entry of the checkout's tiers and of the store's confidential tier.</returns>
    internal CorpusScanner.Result Scan() => CorpusScanner.Scan(Corpus, StoreCorpus);

    /// <summary>The oracle root an entry's baseline tree lives under.</summary>
    /// <param name="entry">The corpus entry.</param>
    /// <returns>The store's oracle root for a store entry, <c>paths.oracle</c> otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    internal string OracleFor(CorpusEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // `InStore` is only ever true when a store was resolved, so the suppression is the scan's
        // own invariant restated rather than a hope about a caller: CorpusScanner sets the flag in
        // exactly one place, under `storeCorpusRoot is not null`.
        return entry.InStore ? Store!.Oracle : Oracle;
    }

    /// <summary>The run root an entry's candidate render and score are written under.</summary>
    /// <param name="entry">The corpus entry.</param>
    /// <returns>The store's run root for a store entry, <c>paths.runs</c> otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    internal string RunsFor(CorpusEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.InStore ? Store!.Runs : Runs;
    }

    /// <summary>
    /// The public tier's roots and no store, for a verb FS-13 does not let read one.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The committed pins.</param>
    /// <param name="corpusRoot">The corpus root the verb resolved.</param>
    /// <param name="corpusName">That root, as output names it.</param>
    /// <returns>Roots with <see cref="Store"/> null on every machine.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <strong>Three verbs take this rather than the run's own policy, and each for a stated
    /// reason.</strong> <c>run --nightly</c> and <c>rebaseline</c> gate on a band baseline, and a
    /// confidential file has none — <c>spec/corpus-baseline.json</c> is committed, so a CNF row in it
    /// would be the per-file record §1.6 forbids, and <c>BandBaseline</c> refuses one. FS-13
    /// <c>OPEN-34</c> is where that is decided; until it is, both refuse a confidential entry exactly
    /// as they did before a store existed. <c>competitors</c> takes it because §6.4 publishes what a
    /// benchmark run produces.
    /// </remarks>
    internal static TierRoots PublicOnly(
        string repoRoot,
        HarnessConfig config,
        string corpusRoot,
        string corpusName)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(corpusRoot);
        ArgumentNullException.ThrowIfNull(corpusName);

        return new TierRoots(
            corpusRoot,
            corpusName,
            RepoLocator.Absolute(repoRoot, config.Paths.Oracle),
            RepoLocator.Absolute(repoRoot, config.Paths.Runs),
            Store: null);
    }

    /// <summary>
    /// Resolves the roots for one invocation, without asking whether the public corpus is there.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The committed pins.</param>
    /// <param name="corpusOverride"><c>--corpus</c>, or null.</param>
    /// <param name="policy">What FS-13 §1.6 permits this run.</param>
    /// <returns>The roots.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than the override is null.</exception>
    internal static TierRoots Resolve(
        string repoRoot,
        HarnessConfig config,
        string? corpusOverride,
        IsolationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(policy);

        string corpus = corpusOverride is null
            ? RepoLocator.Absolute(repoRoot, config.Paths.Corpus)
            : Path.GetFullPath(corpusOverride);

        return new TierRoots(
            corpus,
            RepoLocator.Display(repoRoot, corpus),
            RepoLocator.Absolute(repoRoot, config.Paths.Oracle),
            RepoLocator.Absolute(repoRoot, config.Paths.Runs),
            policy.Store);
    }
}
