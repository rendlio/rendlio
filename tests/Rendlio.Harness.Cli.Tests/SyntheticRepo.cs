using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// A repository in the FS-13 §1.2 shape, in a temp directory, with everything a scoring run reads
/// and nothing else.
/// </summary>
/// <remarks>
/// <para><strong>Nothing built here scores a corpus file.</strong> The attestation this writes is
/// true of its own directory and of nothing else. What it buys is the only view of the scoring path
/// that exists on a repository where no corpus file may be scored — a two-PDF pair copied out of
/// <c>spec/fixtures/HARNESS/</c>, an oracle record over it, and a font profile of one fabricated
/// file. No corpus workbook, no Excel oracle, no artefact that outlives the test.</para>
/// <para><strong>Why it still writes its own <c>signedDate</c>.</strong> RUBRIC §12 was signed on
/// 2026-11-27 (RE-1144), so the committed config would grant the corpus authority. The
/// <c>signed</c> parameter stays because the rows that exercise the refusal need a repository the
/// gate says no to, and taking it from the committed file would have made those rows lapse the day
/// the operator signed — which is the day they became the only ones left.</para>
/// <para>The rubric it writes states the version the committed one states, read at construction, so
/// the two cannot drift and the version check is exercised against a real value.</para>
/// <para><strong>Shared by two suites, and that is the point of the pair.</strong>
/// <c>ScoreVerbTests</c> drives <c>harness score</c> over it and <c>CompetitorVerbTests</c> drives
/// <c>harness competitors</c>, which is FS-13 §6 rule 1's claim made checkable: the same tree, the
/// same oracle and the same steps 2–6, with only step 1 swapped. Two copies of this fixture would
/// have let the two paths quietly diverge in exactly the way that rule forbids.</para>
/// </remarks>
internal sealed class SyntheticRepo : IDisposable
{
    /// <summary>
    /// How long a <see cref="BlockOnRenderOf"/> render blocks: six times
    /// <see cref="ShortBudget"/>, so the run cannot still be waiting when the assertions are made,
    /// and finite, so a row that somehow outran the budget costs the suite two minutes on an
    /// abandoned background thread rather than hanging it.
    /// </summary>
    internal static readonly TimeSpan BlockedRender = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The budget a row driving <see cref="BlockOnRenderOf"/> gives the run.
    /// </summary>
    /// <remarks>
    /// <para><strong>Bounded from BELOW by the healthy files in the same corpus, and that bound is
    /// the whole reason this number is large.</strong> The budget is per file and EVERY file in the
    /// run gets it — including the identical pairs a row uses as controls — so the quantity this
    /// must clear is not the blocked render at all, it is what an ordinary §3 run costs on the
    /// slowest box the suite will ever meet.</para>
    /// <para><strong>Both failure modes have been observed here, which is why the margin is 20× and
    /// not 5×.</strong> At <em>one</em> second the first draft timed the whole corpus out — a cold
    /// test host JITs the §3 pipeline on the first file it scores — and the row still passed its
    /// exit-code assertion while asserting nothing it meant to, which is the nastier of the two. At
    /// <em>five</em> seconds it failed once in four full-assembly runs, on the run that took 1 m 50 s
    /// against a normal 26–34 s: the controls, not the blocked file, went over. Five seconds was
    /// about ten times a warm file and about five times a loaded one, and five was not enough.
    /// Twenty is roughly twenty times a warm file here and comfortably over the Linux container,
    /// where this assembly runs about four times slower than on this box.</para>
    /// <para><strong>What it costs, stated because it is not free:</strong> a row driving
    /// <see cref="BlockOnRenderOf"/> waits this out, so each one adds about twenty seconds of
    /// wall-clock. There is no cheaper shape — the run's cost IS the budget, and every way of
    /// shrinking it shrinks the margin by the same factor. Two rows pay it.</para>
    /// <para>Whole seconds because <c>RunBudget.Spell</c> rounds to them, and a budget that spelled
    /// itself <c>0 s</c> would put a figure in <c>HRN024</c>'s message no reader could act on.</para>
    /// </remarks>
    internal static readonly TimeSpan ShortBudget = TimeSpan.FromSeconds(20);

    /// <summary>The engine name the pair adapter reports.</summary>
    internal const string EngineName = "Rendlio Sheets";

    /// <summary>The version the pair adapter reports — the run directory's first segment.</summary>
    internal const string EngineVersion = "0.0.0-synthetic";

    /// <summary>The Excel build this repository's oracle records.</summary>
    internal const string Build = "16.0.19029.20144";

    /// <summary>Its channel code — FS-13 §2.3 keys the tree on both halves.</summary>
    internal const string Channel = "MEC";

    /// <summary>The release this repository declares — RUBRIC §8's release under test.</summary>
    internal const string Release = "M1";

    /// <summary>The committed fixture area the two PDFs come out of.</summary>
    internal const string FixtureArea = "HARNESS";

    /// <summary>The pair whose two documents are byte-identical (FS-13 §Fixtures).</summary>
    internal const string IdenticalPair = "harness-identical-pair";

    /// <summary>The pair whose candidate carries a numeric typo.</summary>
    internal const string NumberTypoPair = "harness-number-typo";

    /// <summary>The oracle half of a committed pair.</summary>
    internal const string OraclePdf = "oracle.pdf";

    /// <summary>The candidate half of a committed pair.</summary>
    internal const string CandidatePdf = "candidate.pdf";

    /// <summary>The FS-13 §2.5 profile a scoring run uses unless the caller names another.</summary>
    internal const string DefaultProfile = "ofl-only";

    private const string FontFile = "Synthetic-Regular.ttf";

    private readonly bool signed;
    private readonly bool pinned;
    private readonly string attestedVersion;
    private readonly string? confidentialMachine;

    /// <summary>Builds the tree.</summary>
    /// <param name="signed">Whether the configuration attests RUBRIC §12's signatures.</param>
    /// <param name="attestedVersion">
    /// The rubric version the configuration attests, or null for the one the document states.
    /// </param>
    /// <param name="pinned">Whether the configuration pins an oracle build.</param>
    /// <param name="profile">
    /// The FS-13 §2.5 profile this repository locks and declares. <c>ms-fonts</c> for a competitor
    /// run, which FS-13 §6 rule 5 fixes to that profile's machine configuration.
    /// </param>
    /// <param name="secondProfile">
    /// A second profile to lock and declare, or null for a one-profile repository. FS-13 §4.1 and
    /// §4.2 both run "both profiles", so the rows about <c>harness run</c> need a configuration that
    /// pins two — a gate measured under one would pass a claim about two.
    /// </param>
    /// <param name="confidentialMachine">
    /// The machine name this repository's <c>confidentialRunner</c> block registers, or null for a
    /// repository that declares no store — which is every caller but
    /// <c>ConfidentialStoreTests</c>, and is what keeps every other row a public-mode row on every
    /// machine. When set, a store directory is created as a SIBLING of the repository root rather
    /// than inside it, because FS-13 §1.6's store lives outside every checkout.
    /// </param>
    internal SyntheticRepo(
        bool signed,
        string? attestedVersion = null,
        bool pinned = true,
        string profile = DefaultProfile,
        string? secondProfile = null,
        string? confidentialMachine = null)
    {
        this.signed = signed;
        this.pinned = pinned;
        this.confidentialMachine = confidentialMachine;
        Profile = profile;
        Profiles = secondProfile is null ? [profile] : [profile, secondProfile];

        Root = Path.Combine(
            Path.GetTempPath(),
            "rh-score-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

        Store = confidentialMachine is null ? null : new ConfidentialStore(Root + "-store");
        if (Store is not null)
        {
            Directory.CreateDirectory(Store.Root);
        }
        RubricVersion = RubricDocument.Version(TestCorpus.RepoRoot).Version!;
        this.attestedVersion = attestedVersion ?? RubricVersion;

        WriteRubric();
        foreach (string name in Profiles)
        {
            WriteFontProfile(name);
        }

        WriteRebaselineLog();
        WriteRegistry();
        WriteGateInputs();
        WriteConfig();
    }

    /// <summary>The synthetic repository's root.</summary>
    internal string Root { get; }

    /// <summary>The FS-13 §2.5 profile it locks — the first, where it locks two.</summary>
    internal string Profile { get; }

    /// <summary>Every profile it locks and declares, in the order the configuration pins them.</summary>
    internal IReadOnlyList<string> Profiles { get; }

    /// <summary>The version its <c>docs/RUBRIC.md</c> states.</summary>
    internal string RubricVersion { get; }

    /// <summary>How many candidate renders an adapter over this repository was asked for.</summary>
    internal int Renders { get; private set; }

    /// <summary>The committed pair an adapter over this repository renders.</summary>
    internal string Pair { get; private set; } = IdenticalPair;

    /// <summary>
    /// What the pair adapter's fake engine says its compat report said, or null for a run that
    /// wrote none.
    /// </summary>
    /// <remarks>
    /// Null by default, because most rows over this repository are about the pipeline and not about
    /// RUBRIC §8: an adapter with nothing to say about a report says nothing, and the
    /// honest-flagging rows set this to the document they are about.
    /// </remarks>
    internal CompatReportFacts? Report { get; set; }

    /// <summary>
    /// What the fake engine's compat report says for one entry, overriding <see cref="Report"/>.
    /// </summary>
    /// <remarks>
    /// A run over a population needs a report per file: RUBRIC §8's aggregate is only
    /// interesting when the files in it do not all give the same answer. Keyed by corpus id,
    /// which the adapter recovers from the workbook path it is handed — the entry directory's
    /// own name (FS-13 §1.2).
    /// </remarks>
    internal Dictionary<string, CompatReportFacts?> ReportOf { get; } =
        new(StringComparer.Ordinal);

    /// <summary>
    /// What one entry's oracle sidecar records for <c>sheetPages</c>, keyed by corpus id.
    /// </summary>
    /// <remarks>
    /// Absent means a <strong>v1</strong> sidecar — the shape FS-13 §2.2 rule 3's amendment keeps
    /// readable — which is the default here because most rows over this repository are about
    /// something else, and a fabricated per-sheet reading on every entry would make the one row
    /// that is about a v1 indistinguishable from a bug.
    /// </remarks>
    internal Dictionary<string, IReadOnlyList<OracleSheetPages>> SheetPagesOf { get; } =
        new(StringComparer.Ordinal);

    /// <summary>
    /// Corpus ids whose render throws an exception the scoring loop never predicted, keyed by id.
    /// </summary>
    /// <remarks>
    /// <para>Not <see cref="RenderExitCode"/>, which is a render that <em>returned</em> and said it
    /// failed — a fidelity result the pipeline classifies. This is the shape the loop has no branch
    /// for: something inside FS-13 §3 threw. It is a real shape and not a hypothetical one, and the
    /// throw used here is the framework exception that made it so, because the escape it models came
    /// out of pdfium's own wrapper as a <see cref="Exception"/> with no type of its own.</para>
    /// <para>Raised at the adapter because that is the one seam a test owns on the pipeline's
    /// inside. Which step throws does not matter to what is being asserted: the run's obligation is
    /// to the ids it has not reached yet, and that obligation is the same wherever the throw
    /// happened.</para>
    /// </remarks>
    internal HashSet<string> ThrowOnRenderOf { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Corpus ids whose render ends in an <see cref="OperationCanceledException"/>, keyed by id.
    /// </summary>
    /// <remarks>
    /// <para>The exception the scoring loop's seam must <em>not</em> contain, and the one case
    /// <see cref="ThrowOnRenderOf"/> cannot model: cancellation is the caller's decision about the
    /// whole run, so a file it interrupted has no verdict and neither has the file after it. A seam
    /// that caught this one would answer a cancelled run with an exit code and a list of files it
    /// "could not measure", which reads as a run that finished.</para>
    /// <para>Distinct from a run started with an already-cancelled token, which the nightly's own
    /// row drives: that one never enters FS-13 §3 at all — the scheduled task is created cancelled
    /// and the loop's guard sees it — so it leaves this seam unexercised. Here the pipeline is entered
    /// and cancellation is observed inside it, which is where the filter is.</para>
    /// </remarks>
    internal HashSet<string> CancelOnRenderOf { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Corpus ids whose render blocks for <see cref="BlockedRender"/> without observing its token.
    /// </summary>
    /// <remarks>
    /// <para>The other half of FS-13 <c>OPEN-37</c>'s failure mode, and the half a
    /// <see cref="ThrowOnRenderOf"/> row cannot reach: the mirror's <c>PUB-0289</c> did not throw,
    /// it simply never came back, and a nightly was still on it twenty-five minutes later. What
    /// makes this fixture the right shape is the <em>ignored token</em> — <c>PDFtoImage</c>'s
    /// <c>Conversion.ToImage</c> takes none at all, so a block that unwound the moment the scoring
    /// loop gave up would assert a cooperation the real call cannot offer, and a budget that only
    /// worked against cooperative work would be no budget.</para>
    /// <para>Raised at the adapter for <see cref="ThrowOnRenderOf"/>'s reason. The span is finite
    /// and the token IS observed once it elapses, which is the fixture's own hygiene rather than
    /// the model: a suite must not leak a thread that blocks for ever, and by the time it elapses
    /// the assertion has long been made against a run that moved on without it.</para>
    /// </remarks>
    internal HashSet<string> BlockOnRenderOf { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Corpus ids whose render writes a document with an oversized media box instead of the pair's
    /// candidate half.
    /// </summary>
    /// <remarks>
    /// The one document shape no committed pair under <c>spec/fixtures/HARNESS/</c> holds and none
    /// should: a page past FS-13 <c>OPEN-36</c>'s raster budget is the input to a refusal, not to a
    /// comparison, so a pair carrying one would have nothing to be a pair of. The richer writer
    /// <c>tests/Rendlio.Harness</c> uses to author those pairs is not reachable from this assembly —
    /// that suite is a test assembly of its own and this project takes no reference to it — so
    /// <see cref="OversizedPdf"/> writes the little this needs.
    /// </remarks>
    internal HashSet<string> OversizedCandidateOf { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Corpus ids the fake engine reads and finds nothing to print in: exit 3, no document, and a report
    /// whose only sheet has no page.
    /// </summary>
    internal HashSet<string> FindsNothingIn { get; } = new(StringComparer.Ordinal);

    /// <summary>The pins of every render, in the order they were asked for.</summary>
    internal ConcurrentQueue<CandidateRenderOptions> Asked { get; } = new();

    /// <summary>Which committed pair each entry was written from, so that one run can hold several.</summary>
    private readonly Dictionary<string, string> _pairs = new(StringComparer.Ordinal);

    /// <summary>
    /// What the fake engine exits with. Zero — a render that succeeded — unless a row sets it.
    /// </summary>
    /// <remarks>
    /// A non-zero value is a render that <em>failed</em>, so the adapter writes no PDF and reports
    /// no compat report whatever <see cref="Report"/> and <see cref="ReportOf"/> hold: the knob
    /// means one thing, which is that the engine did not produce output for this file. That is the
    /// tree's own state for some corpus workbooks today, and it is how a verb whose whole input is
    /// the candidate's <c>sheets[]</c> is shown what it does with a file it cannot read.
    /// </remarks>
    internal int RenderExitCode { get; set; }

    /// <summary>Its corpus root.</summary>
    internal string CorpusRoot => Path.Combine(Root, "corpus");

    /// <summary>Writes one corpus entry, its sidecar, and — unless asked not to — its oracle.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="fixtureId">The committed pair whose two PDFs stand in for oracle and candidate.</param>
    /// <param name="oracle">Whether to write the oracle PDF and its sidecar.</param>
    /// <param name="features">
    /// The sidecar's feature tags — <em>T(f)</em>. Every one must exist in the copied
    /// <c>spec/features.yaml</c>; the default is the one <c>TestCorpus</c> uses, whose milestone
    /// is M1.
    /// </param>
    /// <param name="workbookFrom">
    /// A committed workbook to copy in as the entry's <c>input.xlsx</c>, repo-relative, or null for
    /// a byte string that is not a package.
    /// </param>
    /// <remarks>
    /// <para><strong>Why the default is deliberately not a package.</strong> Nothing in the scoring
    /// path reads the workbook except FS-13 §3 step 4's probe — the adapter here stands in for step
    /// 1 and returns a committed PDF — so a byte string keeps the tree honest about what a synthetic
    /// run measures, and it is the shortest route to step 4's refusal arm.</para>
    /// <para><strong>And why a caller may ask for a real one.</strong> Since RE-1086 both halves of
    /// step 4 run for real, and "a workbook-backed run records no <c>HRN013</c>" is a claim only a
    /// readable package can carry. The sidecar hash and the oracle record are computed from whatever
    /// bytes land, so either choice produces a tree that validates.</para>
    /// <para><strong>Pass the tags by name.</strong> <paramref name="features"/> is <c>params</c> and
    /// so must stay last, which puts <paramref name="workbookFrom"/> — also a string — in the slot
    /// ahead of it: a tag handed over positionally would bind to the workbook path instead, and
    /// compile. Every call site therefore writes <c>features: [...]</c>.</para>
    /// </remarks>
    internal void WriteEntry(
        string id,
        string fixtureId,
        bool oracle = true,
        string? workbookFrom = null,
        params string[] features) =>
        WriteEntryIn(CorpusScanner.PublicTierDirectory, id, fixtureId, oracle, workbookFrom, features);

    /// <summary>Writes one corpus entry into a named tier.</summary>
    /// <param name="tier">
    /// <c>public</c> or <c>confidential</c> (FS-13 §1.2). The confidential tier is what the export's
    /// §1.6 rows need: a file counted by every aggregate number and named by no per-file row.
    /// </param>
    /// <param name="id">The corpus id.</param>
    /// <param name="fixtureId">The committed pair whose two PDFs stand in for oracle and candidate.</param>
    /// <param name="oracle">Whether to write the oracle PDF and its sidecar.</param>
    /// <param name="workbookFrom">
    /// A committed workbook to copy in as the entry's <c>input.xlsx</c>, repo-relative, or null for
    /// a byte string that is not a package.
    /// </param>
    /// <param name="features">The sidecar's feature tags — <em>T(f)</em>.</param>
    /// <remarks>
    /// <strong>A name of its own rather than a fourth overload of <see cref="WriteEntry"/>, and the
    /// tier first.</strong> Both take a <c>string</c> id and a <c>string</c> fixture id and end in a
    /// <c>params string[]</c> of feature tags, so an overload taking the tier third would make
    /// <c>WriteEntry(id, pair, "F-NUM-locale")</c> compile — binding a feature tag to the tier and
    /// writing the entry into a directory named after it. Nothing would fail; the run would just
    /// score a tier no scanner enumerates. The distinct name and the moved parameter close that by
    /// construction rather than by every caller remembering to write <c>oracle:</c>.
    /// </remarks>
    internal void WriteEntryIn(
        string tier,
        string id,
        string fixtureId,
        bool oracle = true,
        string? workbookFrom = null,
        params string[] features)
    {
        Pair = fixtureId;
        _pairs[id] = fixtureId;

        byte[] workbook = workbookFrom is null
            ? Encoding.UTF8.GetBytes("synthetic workbook for " + id)
            : File.ReadAllBytes(
                Path.Combine(
                    TestCorpus.RepoRoot,
                    workbookFrom.Replace('/', Path.DirectorySeparatorChar)));
        string entry = Path.Combine(CorpusRoot, tier, id);
        Directory.CreateDirectory(entry);
        File.WriteAllBytes(Path.Combine(entry, CorpusScanner.WorkbookFileName), workbook);
        Write(
            Path.Combine(entry, CorpusScanner.SidecarFileName),
            TestCorpus.ValidSidecar(id, TestCorpus.Hash(workbook), "S", features));

        if (!oracle)
        {
            return;
        }

        byte[] pdf = File.ReadAllBytes(Fixture(fixtureId, OraclePdf));
        string tree = Path.Combine(Root, "oracle", Build + "-" + Channel);
        Directory.CreateDirectory(tree);
        File.WriteAllBytes(Path.Combine(tree, id + OracleRecord.PdfSuffix), pdf);
        Write(
            Path.Combine(tree, id + OracleRecord.FileSuffix),
            new OracleRecord(
                id,
                TestCorpus.Hash(workbook),
                Build,
                Channel,
                new DateTimeOffset(2026, 3, 14, 9, 0, 0, TimeSpan.Zero),
                "synthetic-rig",
                TestCorpus.Hash(pdf),
                TestCorpus.Hash([1]),
                TestCorpus.Hash([2]),
                SheetPagesOf.TryGetValue(id, out IReadOnlyList<OracleSheetPages>? sheets)
                    ? sheets
                    : null).ToJson());
    }

    /// <summary>Replaces the copied registry with a document the loader cannot parse.</summary>
    /// <remarks>
    /// An unterminated flow mapping, which is a <c>YamlException</c> and so <c>GEN001</c>'s
    /// sibling <c>GEN002</c> — a registry that is present and will not read, rather than one
    /// that is absent. The distinction matters to the arm under test only in the finding text,
    /// and this is the half an operator is likelier to produce by hand.
    /// </remarks>
    internal void BreakRegistry() => Write(
        Path.Combine(Root, "spec", "features.yaml"),
        "version: 1\nfeatures:\n  - { id: F-NUM-locale, area: NUM\n");

    /// <summary>Writes this repository's <c>tools/competitors.lock.json</c>.</summary>
    /// <param name="json">The manifest's text.</param>
    /// <remarks>
    /// Written rather than copied from the committed one: the committed manifest pins nothing (FS-13
    /// OPEN-6), so a suite that used it could only ever exercise the refusal.
    /// </remarks>
    internal void WriteCompetitorLock(string json) =>
        Write(
            Path.Combine(Root, CompetitorLockReader.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            json);

    /// <summary>This repository's configuration, as its own reader loads it.</summary>
    /// <returns>The configuration.</returns>
    internal HarnessConfig Config()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Load(Root);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Config.ShouldNotBeNull();
    }

    /// <summary>Counts one render — what an adapter over this repository calls when asked for one.</summary>
    internal void CountRender() => Renders++;

    /// <summary>
    /// The registered store, or null for a repository that declares none — which is every one this
    /// suite builds except <c>ConfidentialStoreTests</c>'.
    /// </summary>
    internal ConfidentialStore? Store { get; }

    /// <summary>
    /// This repository's tier roots. Public mode unless the constructor was given a machine name:
    /// with no <c>confidentialRunner</c> block there is no store, and every verb behaves exactly as
    /// it did before one could exist.
    /// </summary>
    /// <returns>The roots.</returns>
    internal TierRoots Roots() =>
        Store is null
            ? TierRoots.PublicOnly(Root, Config(), CorpusRoot, "corpus")
            : TierRoots.Resolve(Root, Config(), CorpusRoot, Policy());

    /// <summary>What FS-13 §1.6 permits a run over this repository.</summary>
    /// <returns>The policy — public unless a store was registered.</returns>
    internal IsolationPolicy Policy() =>
        Store is null ? IsolationPolicy.Public : new IsolationPolicy(IsolationMode.Confidential, Store);

    /// <summary>
    /// Writes a confidential entry into the registered store, with its oracle in the store's own
    /// tree — FS-13 §1.2's store layout, which is where a `CNF-` entry has to be to be scored at
    /// all.
    /// </summary>
    /// <param name="id">The corpus id; <c>CNF-nnnn</c>.</param>
    /// <param name="fixtureId">The committed pair whose halves stand in for the render and oracle.</param>
    /// <param name="features">Feature ids for the sidecar.</param>
    /// <exception cref="InvalidOperationException">This repository registered no store.</exception>
    internal void WriteStoreEntry(string id, string fixtureId, params string[] features)
    {
        if (Store is null)
        {
            throw new InvalidOperationException(
                "this repository declares no confidentialRunner block, so it has no store to write "
                    + "into — pass a machine name to the constructor.");
        }

        Pair = fixtureId;

        byte[] workbook = Encoding.UTF8.GetBytes("synthetic confidential workbook for " + id);
        string entry = Path.Combine(
            Store.Corpus,
            CorpusScanner.ConfidentialTierDirectory,
            id);
        Directory.CreateDirectory(entry);
        File.WriteAllBytes(Path.Combine(entry, CorpusScanner.WorkbookFileName), workbook);
        Write(
            Path.Combine(entry, CorpusScanner.SidecarFileName),
            TestCorpus.ValidSidecar(id, TestCorpus.Hash(workbook), "S", features));

        byte[] pdf = File.ReadAllBytes(Fixture(fixtureId, OraclePdf));
        string tree = Path.Combine(Store.Oracle, Build + "-" + Channel);
        Directory.CreateDirectory(tree);
        File.WriteAllBytes(Path.Combine(tree, id + OracleRecord.PdfSuffix), pdf);
        Write(
            Path.Combine(tree, id + OracleRecord.FileSuffix),
            new OracleRecord(
                id,
                TestCorpus.Hash(workbook),
                Build,
                Channel,
                new DateTimeOffset(2026, 3, 14, 9, 0, 0, TimeSpan.Zero),
                "synthetic-rig",
                TestCorpus.Hash(pdf),
                TestCorpus.Hash([1]),
                TestCorpus.Hash([2]),

                // Read from the same dictionary a checkout entry's sidecar is written from, and
                // absent still means a v1 sidecar. Hard-coding null here would make the store the
                // one tier `pagecount` could never count — that verb's whole input is the oracle's
                // `sheetPages` — so the confidential arm of the one verb that reads it would be
                // unreachable from this suite rather than merely unwritten.
                SheetPagesOf.TryGetValue(id, out IReadOnlyList<OracleSheetPages>? sheets)
                    ? sheets
                    : null).ToJson());
    }

    /// <summary>
    /// Writes one FS-13 §1.8 battery run into the store: a population directory, a ledger, a plan,
    /// an export document and one oracle export per opened handle.
    /// </summary>
    /// <param name="handles">
    /// One entry per ledger row: the handle, whether the FS-12 §5 screen passed it, and whether
    /// desktop Excel opened it. A screened-out handle is absent from the export document entirely,
    /// which is §1.8 rule 3 — it never reaches the rig.
    /// </param>
    /// <param name="fixtureId">
    /// The committed pair whose oracle half stands in for every handle's export, and whose candidate
    /// half the pair adapter copies as the render.
    /// </param>
    /// <returns>The run id the ledger produces.</returns>
    /// <exception cref="InvalidOperationException">This repository registered no store.</exception>
    /// <remarks>
    /// The population files are byte strings and not packages, for the reason
    /// <see cref="WriteEntry"/>'s remarks give about a corpus entry's workbook: the pair adapter
    /// stands in for step 1, so nothing reads them except step 4's probe, whose refusal arm is a
    /// measured empty set. A committed workbook from a battery population is the one thing §1.8
    /// forbids outright, and a synthetic one under <c>%TEMP%</c> is not that.
    /// </remarks>
    internal string WriteBatteryRun(
        IReadOnlyList<(string Handle, bool ParseOk, bool Opened)> handles,
        string fixtureId = IdenticalPair)
    {
        ArgumentNullException.ThrowIfNull(handles);

        if (Store is null)
        {
            throw new InvalidOperationException(
                "this repository declares no confidentialRunner block, so it has no store to write "
                    + "a battery run into — pass a machine name to the constructor.");
        }

        Pair = fixtureId;
        BatteryPopulation = Root + "-population";
        Directory.CreateDirectory(BatteryPopulation);

        var rows = new List<BatteryLedgerRow>();
        foreach ((string handle, bool parseOk, bool _) in handles)
        {
            string relativePath = "batch/" + handle.ToLowerInvariant() + "-file";
            byte[] bytes = Encoding.UTF8.GetBytes("synthetic battery file for " + handle);
            string absolute = Path.Combine(
                BatteryPopulation,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.WriteAllBytes(absolute, bytes);

            rows.Add(new BatteryLedgerRow(
                handle,
                relativePath,
                TestCorpus.Hash(bytes),
                BatteryFileClass.InScope,
                parseOk ? BatteryLedger.ParseOk : nameof(ScreenOutcome.LimitTrip),
                parseOk ? null : "W8003"));
        }

        string runId = BatteryLedger.RunId(rows);
        string directory = BatteryRunPaths.Root(Store, runId);
        Directory.CreateDirectory(directory);

        File.WriteAllBytes(
            Path.Combine(directory, BatteryLedger.FileName),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(BatteryLedger.Render(rows)));

        Write(
            Path.Combine(directory, BatteryDocuments.PlanFileName),
            BatteryDocuments.Render(new BatteryPlanDocument(
                BatteryDocuments.SchemaVersion,
                "synthetic",
                BatteryPopulation.Replace('\\', '/'),
                runId,
                handles.Count,
                [new BatteryClassCount(nameof(BatteryFileClass.InScope), handles.Count)],
                handles.Count,
                0,
                handles.Count,
                "1",
                [.. rows.Where(row => !row.ParsedCleanly)
                    .Select(_ => new BatteryCodeCount("W8003", 1))])));

        (string Handle, bool ParseOk, bool Opened)[] queued =
            [.. handles.Where(entry => entry.ParseOk)];

        Write(
            Path.Combine(directory, BatteryDocuments.ExportFileName),
            BatteryDocuments.Render(new BatteryExportDocument(
                BatteryDocuments.SchemaVersion,
                runId,
                Build + "-" + Channel,
                queued.Count(entry => entry.Opened),
                queued.Count(entry => !entry.Opened),
                queued.Count(entry => !entry.Opened),
                Abandoned: null,
                [
                    .. queued.Select(entry => new BatteryExportRow(
                        entry.Handle,
                        entry.Opened ? BatteryExport.Opened : BatteryExport.Refused,
                        entry.Opened ? null : "the synthetic rig declined it")),
                ])));

        byte[] pdf = File.ReadAllBytes(Fixture(fixtureId, OraclePdf));
        string oracleTree = BatteryRunPaths.Oracle(directory);
        Directory.CreateDirectory(oracleTree);

        foreach ((string handle, bool _, bool _) in queued.Where(entry => entry.Opened))
        {
            File.WriteAllBytes(Path.Combine(oracleTree, handle + OracleRecord.PdfSuffix), pdf);
            Write(
                Path.Combine(oracleTree, handle + OracleRecord.FileSuffix),
                new OracleRecord(
                    handle,
                    TestCorpus.Hash(Encoding.UTF8.GetBytes("synthetic battery file for " + handle)),
                    Build,
                    Channel,
                    new DateTimeOffset(2026, 3, 14, 9, 0, 0, TimeSpan.Zero),
                    "synthetic-rig",
                    TestCorpus.Hash(pdf),
                    TestCorpus.Hash([1]),
                    TestCorpus.Hash([2])).ToJson());
        }

        return runId;
    }

    /// <summary>The population directory a battery run over this repository walks, or null.</summary>
    internal string? BatteryPopulation { get; private set; }

    /// <summary>Runs <c>harness battery</c> over this repository with the pair adapter.</summary>
    /// <param name="options">The verb's options.</param>
    /// <param name="host">The machine facts the leak guard refuses, or null for neither.</param>
    /// <param name="ct">
    /// Cancellation, handed to the verb verbatim. Defaulted, so every row that is not about
    /// cancellation reads as it did before this parameter existed; a row that IS about it passes an
    /// already-cancelled token, which is the only way to ask what the verb does with one without a
    /// race.
    /// </param>
    /// <returns>The exit code and both streams, LF-normalised.</returns>
    internal async Task<(int Exit, string Stdout, string Stderr)> Battery(
        BatteryRun.Options options,
        BatteryRun.Host? host = null,
        CancellationToken ct = default)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = await BatteryRun.ExecuteAsync(
            Root,
            Config(),
            Policy(),
            options,
            host ?? new BatteryRun.Host(null, null),
            stdout,
            stderr,
            Adapter,
            ct);

        return (exit, Normalise(stdout), Normalise(stderr));
    }

    /// <summary>Runs <c>harness score</c> over this repository with the pair adapter.</summary>
    /// <param name="fileBudget">
    /// FS-13 §3's per-file budget, or null for the shipped fifteen minutes. A row driving
    /// <see cref="BlockOnRenderOf"/> passes a short one; nothing else has a reason to.
    /// </param>
    /// <param name="jobs">How many files are measured at the same time.</param>
    /// <param name="noWorse">Whether the published page-1 table gives the verdict.</param>
    /// <param name="table">A second folder for the page-1 table, or null.</param>
    /// <param name="formulaLibrary">Whether the program is to be taken for one with the formula library.</param>
    /// <param name="main">What is said of main, or null when nobody is to ask.</param>
    /// <param name="against">The folder of an earlier table, or null for the published one.</param>
    /// <returns>The exit code and both streams, LF-normalised.</returns>
    internal async Task<(int Exit, string Stdout, string Stderr)> Score(
        TimeSpan? fileBudget = null,
        int jobs = 1,
        bool noWorse = false,
        string? table = null,
        bool formulaLibrary = false,
        MainState? main = null,
        string? against = null)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        ScoreRun.Outcome outcome = await ScoreRun.ExecuteAsync(
            Root,
            Config(),
            Roots(),
            Policy(),
            new ScoreRun.Options(Profile, null)
            {
                Jobs = jobs,
                NoWorse = noWorse,
                Table = table,
                HasFormulaLibrary = () => formulaLibrary,
                State = _ => main ?? MainState.Unasked,
                Against = against,
            },
            stdout,
            stderr,
            Adapter,
            fileBudget);

        return (outcome.ExitCode, Normalise(stdout), Normalise(stderr));
    }

    /// <summary>
    /// Writes this repository's <c>spec/corpus-sample.json</c> — the declaration FS-13 §1 names.
    /// </summary>
    /// <param name="ids">The ids the sample names.</param>
    /// <param name="tier">The tier it claims, or null to omit the field entirely.</param>
    /// <param name="schemaVersion">The schema version it claims.</param>
    /// <remarks>
    /// Synthetic rather than a copy of the committed file, for the reason every other document here
    /// is: the committed one lists thirty-one ids of the real mirror, and a suite that had to
    /// materialise those thirty-one entries to assert a refusal would be asserting the mirror.
    /// <c>CorpusSmokeSetTests.The_committed_corpus_sample_is_the_smoke_set</c> is what holds the
    /// real file to the real set; this writes the shape.
    /// </remarks>
    internal void WriteCorpusSample(
        IReadOnlyList<string> ids,
        string? tier = CorpusSample.PublicTier,
        int schemaVersion = CorpusSample.SchemaVersion)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var text = new StringBuilder();
        text.Append("{\n  \"schemaVersion\": ")
            .Append(schemaVersion.ToString(CultureInfo.InvariantCulture))
            .Append(",\n");
        if (tier is not null)
        {
            text.Append("  \"tier\": \"").Append(tier).Append("\",\n");
        }

        text.Append("  \"ids\": [");
        for (int index = 0; index < ids.Count; index++)
        {
            text.Append(index == 0 ? "\n    \"" : ",\n    \"").Append(ids[index]).Append('"');
        }

        text.Append(ids.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");

        Write(
            Path.Combine(Root, CorpusSample.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            text.ToString());
    }

    /// <summary>
    /// Writes <c>spec/corpus-sample.json</c> VERBATIM, for shapes the typed writer above cannot
    /// express.
    /// </summary>
    /// <param name="json">The file's exact text.</param>
    /// <remarks>
    /// <see cref="WriteCorpusSample"/> takes an <see langword="int"/> schemaVersion, so every
    /// version it can write is one <c>GetInt32</c> would have read. The shapes that are a JSON
    /// number and NOT an <c>Int32</c> — <c>1.5</c>, <c>99999999999</c> — are reachable only as text,
    /// and they are the ones <see cref="CorpusSample.Read"/> has to answer with a finding rather
    /// than with a parser's stack trace. A probe for them written through the typed writer would be
    /// vacuous.
    /// </remarks>
    internal void WriteCorpusSampleText(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        Write(
            Path.Combine(Root, CorpusSample.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            json);
    }

    /// <summary>Runs <c>harness pdfa-sample</c> over this repository with the pair adapter.</summary>
    /// <param name="outputDirectory">
    /// Where the documents go, repo-relative — defaults to the verb's own default, so a caller that
    /// does not care asserts the shipped destination rather than one invented for the test.
    /// </param>
    /// <param name="adapter">
    /// The engine stand-in, or null for the pair adapter. A row passes its own only to model what
    /// the pair adapter will not do: report a render as finished and leave something other than a
    /// whole document behind it.
    /// </param>
    /// <param name="ct">Cancellation, as the verb threads it into the per-file loop.</param>
    /// <returns>The exit code and both streams, LF-normalised.</returns>
    internal async Task<(int Exit, string Stdout, string Stderr)> PdfaSample(
        string? outputDirectory = null,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapter = null,
        CancellationToken ct = default)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        PdfaSampleRun.Outcome outcome = await PdfaSampleRun.ExecuteAsync(
            Root,
            Config(),
            Roots(),
            Policy(),
            new PdfaSampleRun.Options(
                Profile,
                outputDirectory ?? PdfaSampleRun.DefaultOutputDirectory),
            stdout,
            stderr,
            adapter ?? Adapter,
            ct);

        return (outcome.ExitCode, Normalise(stdout), Normalise(stderr));
    }

    /// <summary>Runs <c>harness pagecount</c> over this repository with the pair adapter.</summary>
    /// <param name="ct">Cancellation, as the verb threads it into the per-file loop.</param>
    /// <returns>The exit code and both streams, LF-normalised.</returns>
    internal async Task<(int Exit, string Stdout, string Stderr)> PageCount(CancellationToken ct = default)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        PageCountRun.Outcome outcome = await PageCountRun.ExecuteAsync(
            Root,
            Config(),
            Roots(),
            Policy(),
            new PageCountRun.Options(Profile, null),
            stdout,
            stderr,
            Adapter,
            ct);

        return (outcome.ExitCode, Normalise(stdout), Normalise(stderr));
    }

    /// <summary>Runs <c>harness run</c> over this repository with the pair adapter.</summary>
    /// <param name="mode">Which of FS-13 §4's two gates to run.</param>
    /// <param name="clock">The run clock, so a suite can drive §4.1's budget and §4.2's expiry.</param>
    /// <param name="machineName">
    /// The machine this run believes it is on, or null for a run that names none — which is every
    /// caller but <c>ConfidentialStoreTests</c>' nightly row, and is what keeps every other row a
    /// public-mode row on every box.
    /// </param>
    /// <param name="fileBudget">
    /// FS-13 §3's per-file budget, forwarded to every leg, or null for the shipped fifteen minutes.
    /// </param>
    /// <param name="ct">Cancellation, as the verb threads it into every leg.</param>
    /// <returns>The exit code and both streams, LF-normalised.</returns>
    /// <remarks>
    /// The world is resolved from the name by <see cref="ConfidentialRunnerMode"/> and not asserted
    /// by this fixture, so a run here is in the mode <c>Program.Dispatch</c> would have put it in
    /// for the same name over the same configuration. Without it, "a nightly reads no store even
    /// where one is registered" could only ever be asserted of a run that had not been told there
    /// was a machine to be on.
    /// </remarks>
    internal async Task<(int Exit, string Stdout, string Stderr)> Run(
        RunMode mode,
        IRunClock? clock = null,
        string? machineName = null,
        TimeSpan? fileBudget = null,
        CancellationToken ct = default)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        HarnessConfig config = Config();
        ConfidentialRunnerMode.Resolution resolved =
            ConfidentialRunnerMode.Resolve(config.ConfidentialRunner, machineName, "harness");
        IsolationPolicy policy = resolved.Policy.ShouldNotBeNull(resolved.Error);

        int exit = await NightlyRun.ExecuteAsync(
            Root,
            config,
            CorpusRoot,
            "corpus",
            new NightlyRun.Options(mode),
            clock ?? new FixedRunClock(),
            stdout,
            stderr,
            policy.Mode,
            Adapter,
            fileBudget,
            ct);

        return (exit, Normalise(stdout), Normalise(stderr));
    }

    /// <summary>
    /// Breaks one profile's FS-13 §2.5 lock, so a leg under it refuses before it meets a file.
    /// </summary>
    /// <param name="name">The profile, which must be one this repository locked.</param>
    /// <remarks>
    /// By rewriting the fabricated font rather than by deleting it or by editing the lock: the
    /// selector's own check is the sha256 of what is on disk against what the lock records, so a
    /// changed byte is the one intervention that exercises the check rather than an earlier
    /// existence test. What the row built on this asserts is a run where one leg produced no band
    /// and the other scored the whole corpus — the shape a partial gate has when the reason is a
    /// profile rather than a file.
    /// </remarks>
    internal void BreakFontProfile(string name)
    {
        File.WriteAllBytes(
            Path.Combine(Root, "fonts", name, FontFile),
            Encoding.UTF8.GetBytes("a different not-a-font, whose hash is not the locked one"));
    }

    /// <summary>Replaces this repository's <c>spec/corpus-baseline.json</c>.</summary>
    /// <param name="rows">One row per <c>(fileId, profile)</c>, as the document writes them.</param>
    internal void WriteBaseline(params BandBaselineEntry[] rows) =>
        Write(
            Path.Combine(Root, BandBaseline.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            BandBaseline.Render(new BandBaselineDocument(BandBaseline.SupportedVersion, rows)));

    /// <summary>Replaces this repository's <c>spec/corpus-waivers.yaml</c> with the given text.</summary>
    /// <param name="yaml">The document.</param>
    internal void WriteWaivers(string yaml) =>
        Write(
            Path.Combine(Root, RegressionWaivers.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            yaml);

    /// <summary>This repository's committed baseline, as its own reader loads it.</summary>
    /// <returns>The document.</returns>
    internal BandBaselineDocument Baseline()
    {
        BandBaseline.Result loaded = BandBaseline.Load(Root);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Document.ShouldNotBeNull();
    }

    /// <summary>This repository's committed freeze marker, as its own reader loads it.</summary>
    /// <returns>The document.</returns>
    internal MergeFreezeDocument Freeze()
    {
        MergeFreeze.Result loaded = MergeFreeze.Load(Root);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Document.ShouldNotBeNull();
    }

    /// <summary>A document one gate mode wrote under <c>paths.runs</c>.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="fileName">The document's name.</param>
    /// <returns>The absolute path.</returns>
    internal string GateFile(RunMode mode, string fileName) =>
        Path.Combine(Root, "runs", NightlyRun.Token(mode), fileName);

    /// <summary>A document one gate mode wrote, LF-normalised.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="fileName">The document's name.</param>
    /// <returns>Its text.</returns>
    internal string ReadGate(RunMode mode, string fileName) =>
        File.ReadAllText(GateFile(mode, fileName)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// The empty-but-valid gate inputs FS-13 §4.2 reads. Written by the constructor, because a run
    /// refuses outright without them and every row here would then be about that refusal.
    /// </summary>
    private void WriteGateInputs()
    {
        WriteBaseline();
        WriteWaivers("version: 1\nwaivers: []\n");
        Write(
            Path.Combine(Root, MergeFreeze.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            MergeFreeze.Render(MergeFreeze.Clear));
    }

    /// <summary>
    /// Runs <c>harness export-benchmarks</c> over this repository (FS-13 §5).
    /// </summary>
    /// <param name="now">
    /// The instant the export is told it ran at — <c>generatedAtUtc</c> and the dated file's stem.
    /// Given rather than read, because the verb's one clock is an argument at the entry point.
    /// </param>
    /// <param name="main">What is said of main, or null for a folder without one.</param>
    /// <returns>The exit code and both streams, LF-normalised.</returns>
    internal (int Exit, string Stdout, string Stderr) Export(DateTimeOffset now, MainState? main = null)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = ExportBenchmarksRun.Execute(
            Root,
            Config(),
            Roots(),
            Policy(),
            Roots,
            new FixedClock(now),
            _ => main ?? new MainState(null, null, "no main"),
            stdout,
            stderr);

        return (exit, Normalise(stdout), Normalise(stderr));
    }

    /// <summary>Writes one prepared <c>score.json</c> into this repository's run tree.</summary>
    /// <param name="id">The corpus id — FS-13 §1.2's third path segment.</param>
    /// <param name="json">The document's text.</param>
    /// <param name="profile">The profile segment, or null for this repository's own.</param>
    /// <param name="version">The engine-version segment, or null for the pair adapter's.</param>
    internal void WriteScore(string id, string json, string? profile = null, string? version = null) =>
        Write(
            Path.Combine(
                Root,
                "runs",
                version ?? EngineVersion,
                profile ?? Profile,
                id,
                ScoreDocument.FileName),
            json);

    /// <summary>Writes one prepared compat report beside a score document (FS-13 §1.2).</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="json">The report's text, in FS-09 §2's shape.</param>
    /// <param name="profile">The profile segment, or null for this repository's own.</param>
    internal void WriteReport(string id, string json, string? profile = null) =>
        Write(
            Path.Combine(
                Root,
                "runs",
                EngineVersion,
                profile ?? Profile,
                id,
                ICandidateAdapter.ReportFileName),
            json);

    /// <summary>One artefact of the committed scoreboard tree, in this repository.</summary>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    internal string BenchmarkFile(string fileName) => Path.Combine(
        Root,
        ExportBenchmarksRun.DirectoryRelativePath.Replace('/', Path.DirectorySeparatorChar),
        fileName);

    /// <summary>One benchmark artefact's text, LF-normalised.</summary>
    /// <param name="fileName">The file's name.</param>
    /// <returns>Its text.</returns>
    internal string ReadBenchmark(string fileName) =>
        File.ReadAllText(BenchmarkFile(fileName)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>A file inside one entry's run directory, under the pair adapter's version.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    internal string RunFile(string id, string fileName) => RunFile(EngineVersion, id, fileName);

    /// <summary>A file inside one entry's run directory (FS-13 §1.2's layout).</summary>
    /// <param name="version">The engine version the run was filed under.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    internal string RunFile(string version, string id, string fileName) =>
        Path.Combine(Root, "runs", version, Profile, id, fileName);

    /// <summary>
    /// A file inside one STORE entry's run directory — §1.2's same shape, rooted at the registered
    /// store instead of at the repository.
    /// </summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="InvalidOperationException">This repository registered no store.</exception>
    internal string StoreRunFile(string id, string fileName) =>
        Path.Combine(
            Store?.Runs ?? throw new InvalidOperationException("this repository declares no store"),
            EngineVersion,
            Profile,
            id,
            fileName);

    /// <summary>A file inside one entry's stored text extraction.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    internal string ExtractionFile(string id, string fileName) =>
        Path.Combine(Root, "runs", TextExtractionStore.DirectoryName, id, fileName);

    /// <summary>One run artefact's text, LF-normalised.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>Its text.</returns>
    internal string Read(string id, string fileName) => Read(EngineVersion, id, fileName);

    /// <summary>One run artefact's text, LF-normalised.</summary>
    /// <param name="version">The engine version the run was filed under.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>Its text.</returns>
    internal string Read(string version, string id, string fileName) =>
        File.ReadAllText(RunFile(version, id, fileName)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>A file of one committed <c>spec/fixtures/HARNESS/</c> pair.</summary>
    /// <param name="fixtureId">The pair's directory name.</param>
    /// <param name="fileName">The file inside it.</param>
    /// <returns>The absolute path.</returns>
    internal static string Fixture(string fixtureId, string fileName) => Path.Combine(
        TestCorpus.RepoRoot,
        "spec",
        "fixtures",
        FixtureArea,
        fixtureId,
        fileName);

    /// <summary>Both streams of one run, LF-normalised.</summary>
    /// <param name="writer">The stream.</param>
    /// <returns>Its text.</returns>
    internal static string Normalise(StringWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        return writer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    public void Dispose()
    {
        // The store first: it is a sibling of the root rather than a child, so deleting the root
        // would leave it behind, and a store left behind in %TEMP% is the one directory in this
        // suite that would look like a real confidential tier to somebody reading the disk. The
        // battery population is a sibling too, for the same reason and one of its own: FS-13 §1.8's
        // population lives outside every checkout, so a synthetic one has to as well or the rows
        // about `--dir` would be testing a directory shape the verb never sees.
        List<string> trees = [Root];
        if (Store is not null)
        {
            trees.Insert(0, Store.Root);
        }

        if (BatteryPopulation is not null)
        {
            trees.Insert(0, BatteryPopulation);
        }

        foreach (string tree in trees)
        {
            try
            {
                Directory.Delete(tree, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// The render options the last adapter this repository built was given, or null.
    /// </summary>
    /// <remarks>
    /// The single funnel below is where every verb's step 1 is constructed, so this is the one place
    /// that can answer what a verb asked the engine for. It exists because FS-13 §1.8 fixes the
    /// culture a battery render runs under — a stated property of the score rather than a detail —
    /// and <c>ICandidateAdapter.CacheIdentity</c>, which also carries it, is never read by a run
    /// that passes no raster cache. Recorded and never asserted on by the suites that predate it.
    /// </remarks>
    internal CandidateRenderOptions? LastRender { get; private set; }

    /// <summary>
    /// The FS-10 §2 <c>--format</c> of every adapter this repository built, in the order the verb
    /// asked for them.
    /// </summary>
    /// <remarks>
    /// <see cref="LastRender"/> answers for one render and this answers for all of them, which is
    /// the distinction a per-file property needs: a verb that rendered the first file under one
    /// format and the rest under another would satisfy either single-render reading. The pair
    /// adapter copies a committed PDF whatever it is handed, so the format cannot be read back out
    /// of the bytes here — the vector that carries it to a real engine is
    /// <c>RendlioSheetsCli.Arguments</c>, and <c>RendlioSheetsCliTests</c> reads it there.
    /// </remarks>
    internal List<CandidateFormat> RenderedFormats { get; } = [];

    private ICandidateAdapter Adapter(CandidateRenderOptions options)
    {
        Asked.Enqueue(options);
        LastRender = options;
        RenderedFormats.Add(options.Format);
        return new PairAdapter(this, options);
    }

    /// <summary>
    /// A one-page PDF whose media box is 14400 × 14400 pt — the largest page ISO 32000-1 Annex C.2
    /// admits, and at FS-13 §3 step 2's 150 dpi some 900 million pixels.
    /// </summary>
    /// <returns>The document's bytes.</returns>
    /// <remarks>
    /// <para>Written out rather than assembled from a model, because it is one page carrying one
    /// number and nothing else: no content stream (ISO 32000-1 §7.7.3.3 makes <c>/Contents</c>
    /// optional), no resources worth naming, no fonts. pdfium has to open it and report that page's
    /// size, which is all the guard under test reads.</para>
    /// <para>The cross-reference table's offsets are real, though pdfium would rebuild a broken one.
    /// A document pdfium has <em>repaired</em> is a document whose refusal could be about the repair,
    /// and the row this feeds asserts a code — so the bytes must be a PDF rather than something that
    /// survives being read as one.</para>
    /// </remarks>
    private static byte[] OversizedPdf()
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 14400 14400] /Resources << >> >>",
        ];

        var document = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>(objects.Length);

        for (int number = 1; number <= objects.Length; number++)
        {
            offsets.Add(document.Length);
            document.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{objects[number - 1]}\nendobj\n");
        }

        int startxref = document.Length;
        document.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n");

        // Twenty bytes per entry, which ISO 32000-1 §7.5.4 fixes: ten digits, a space, five digits,
        // a space, the type, and a two-byte end-of-line.
        document.Append("0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            document.Append(CultureInfo.InvariantCulture, $"{offset:0000000000} 00000 n \n");
        }

        document.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\n");
        document.Append(CultureInfo.InvariantCulture, $"startxref\n{startxref}\n%%EOF\n");

        return Encoding.ASCII.GetBytes(document.ToString());
    }

    /// <summary>
    /// The instant an export is told it ran at.
    /// </summary>
    /// <remarks>
    /// FS-13 §5.1's dated file and §5.2's <c>generatedAtUtc</c> are the one thing in this tool that
    /// no input carries, and the verb takes them as a <see cref="TimeProvider"/> rather than reading
    /// a clock in the middle of the arithmetic — so a suite can assert the bytes of an aggregate and
    /// not merely their shape.
    /// </remarks>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private void WriteRubric() => Write(
        Path.Combine(Root, "docs", "RUBRIC.md"),
        "# Rendlio Acceptance Rubric (RUBRIC)\n\n**Version:** " + RubricVersion
            + " · **Status:** synthetic copy for a harness self-test\n");

    /// <summary>
    /// The committed <c>spec/features.yaml</c>, copied rather than synthesised: RUBRIC §8's
    /// obligations are milestones out of that file, so a stub registry would let this suite
    /// assert a boundary the real corpus is never judged by.
    /// </summary>
    private void WriteRegistry()
    {
        Directory.CreateDirectory(Path.Combine(Root, "spec"));
        File.Copy(
            Path.Combine(TestCorpus.RepoRoot, "spec", "features.yaml"),
            Path.Combine(Root, "spec", "features.yaml"));
    }

    private void WriteFontProfile(string name)
    {
        // A profile is a hash-locked directory (FS-13 §2.5) and FontProfileSelector will not hand
        // back one it has not verified. One fabricated file is enough to make the lock true of the
        // directory, which is the property the selector checks.
        byte[] font = Encoding.UTF8.GetBytes("not a font, and the lock does not read one");
        string directory = Path.Combine(Root, "fonts", name);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, FontFile), font);

        Write(
            Path.Combine(Root, "spec", "font-profiles", name, "fonts.lock.json"),
            "{\n"
                + "  \"schemaVersion\": 1,\n"
                + "  \"profile\": \"" + name + "\",\n"
                + "  \"state\": \"locked\",\n"
                + "  \"requiredFamilies\": [\"Synthetic\"],\n"
                + "  \"fonts\": [\n"
                + "    {\n"
                + "      \"family\": \"Synthetic\",\n"
                + "      \"file\": \"" + FontFile + "\",\n"
                + "      \"sha256\": \"" + Convert.ToHexStringLower(SHA256.HashData(font)) + "\",\n"
                + "      \"sizeBytes\": " + font.Length.ToString(CultureInfo.InvariantCulture) + "\n"
                + "    }\n"
                + "  ]\n"
                + "}\n");
    }

    /// <summary>
    /// The FS-13 §2.4 step 5 record the pin cites. Written whenever a build is pinned, because
    /// the configuration refuses a pin that cites no accepted review of its own build — the
    /// guard, not a fixture detail.
    /// </summary>
    private void WriteRebaselineLog()
    {
        if (pinned)
        {
            Write(
                Path.Combine(Root, RebaselineLog.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                TestCorpus.RebaselineLogText(Build + "-" + Channel));
        }
    }

    private void WriteConfig() => Write(
        Path.Combine(Root, "spec", "harness-config.yaml"),
        "version: 1\n"
            + "oracle:\n"
            + "  build: " + (pinned ? Build : "null") + "\n"
            + "  channel: " + (pinned ? Channel : "null") + "\n"
            + "  reviewRef: " + (pinned ? TestCorpus.ReviewEntry : "null") + "\n"
            + "fontProfiles:\n"
            + string.Concat(Profiles.Select(name => "  - " + name + "\n"))
            + "paths:\n"
            + "  corpus: corpus\n"
            + "  oracle: oracle\n"
            + "  runs: runs\n"
            + "  fonts: fonts\n"
            + "referenceDate: 2000-01-01\n"
            + "release: " + Release + "\n"
            + "rubric:\n"
            + "  version: " + attestedVersion + "\n"
            + "  signedDate: " + (signed ? "2026-09-01" : "null") + "\n"

            // Written only for a repository that was asked for one. A quoted scalar, because a
            // %TEMP% path on Windows carries backslashes and YAML's plain style would read a
            // `\t` in one as an escape nobody wrote.
            + (Store is null || confidentialMachine is null
                ? string.Empty
                : "confidentialRunner:\n"
                    + "  machine: " + confidentialMachine + "\n"
                    + "  store: \"" + Store.Root.Replace('\\', '/') + "\"\n"));

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(
            path,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The step-1 seam, standing in for the engine: it copies the committed pair's candidate half to
    /// where the pipeline expects the render.
    /// </summary>
    /// <remarks>
    /// FS-13 §6.2 makes step 1 an interface precisely so it can be replaced — by a competitor
    /// adapter there, by this here. Everything downstream of it is the real pipeline.
    /// </remarks>
    private sealed class PairAdapter(SyntheticRepo repo, CandidateRenderOptions options) : ICandidateAdapter
    {
        public string Name => EngineName;

        public string Version => EngineVersion;

        public string CacheIdentity => "synthetic:" + options.FontProfileName + ":" + options.Culture;

        public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
        {
            repo.CountRender();

            if (repo.RenderExitCode != 0)
            {
                // A render that failed: no PDF and no compat report, whatever the repository was
                // told to say about one. See RenderExitCode's remarks.
                return Task.FromResult(
                    new AdapterResult(
                        repo.RenderExitCode,
                        EngineName,
                        EngineVersion,
                        null,
                        "the synthetic engine failed"));
            }

            // The entry directory's name is the corpus id (FS-13 §1.2), which is the only thing
            // an adapter is told about which file it is rendering.
            string id = Path.GetFileName(Path.GetDirectoryName(xlsxPath)!);

            if (repo.FindsNothingIn.Contains(id))
            {
                return Task.FromResult(new AdapterResult(3, EngineName, EngineVersion, null, string.Empty)
                {
                    Report = CompatReportFacts.Empty with { Sheets = [new ReportedSheet("Sheet1", 0, false, 0)] },
                });
            }

            if (repo.ThrowOnRenderOf.Contains(id))
            {
                // THE ONE ANALYZER SUPPRESSION IN src/ OR tests/, and it is declared rather than
                // quiet: CONTRIBUTING.md's Definition of done says "no new analyzer suppressions", so this
                // is a deliberate exception to it with the argument attached, not an oversight.
                //
                // The escape being modelled is a BARE `System.Exception` — measured 2026-12-04, out
                // of `PDFtoImage.Internals.PdfDocument.RenderSubset` over the 360-entry public
                // mirror — and a fixture that threw a named type would assert a shape that never
                // happened. It would also model the WRONG class here: `CompetitorRun.Resolve`'s
                // identity guard throws `InvalidOperationException`, and that one is a run-wide
                // invariant the scoring loop's seam deliberately does NOT contain, so a fixture
                // throwing it would look like the case this seam must not survive rather than the
                // case it must. The narrowest form available — two lines and one rule — because the
                // alternatives are all wider: an `.editorconfig` severity would cover the whole test
                // tree, and a factory returning the same object would evade the analyzer rather than
                // answer it.
#pragma warning disable CA2201 // See above: modelling a bare Exception is the point of this fixture.
                throw new Exception("Unable to allocate pixels for the bitmap.");
#pragma warning restore CA2201
            }

            if (repo.CancelOnRenderOf.Contains(id))
            {
                // Thrown rather than raised through the token, and the difference is the point: what
                // the seam has to tell apart is the TYPE, since by the time it catches, the token it
                // was handed may or may not still be the one that was cancelled. See CancelOnRenderOf.
                throw new OperationCanceledException(
                    "the run was cancelled while this file was inside FS-13 §3");
            }

            if (repo.BlockOnRenderOf.Contains(id))
            {
                // NOT `Task.Delay(…, ct)` and not a token-aware wait: this models the page that
                // cannot be interrupted, so the block has to be one `ct` does not shorten. See
                // BlockOnRenderOf.
                Thread.Sleep(BlockedRender);

                // And here the fixture stops modelling and starts tidying up: whatever the run
                // decided while this was asleep, an abandoned render must not go on to write a
                // candidate PDF into a directory the test is about to delete.
                ct.ThrowIfCancellationRequested();
            }

            if (repo.OversizedCandidateOf.Contains(id))
            {
                File.WriteAllBytes(pdfOutPath, OversizedPdf());
            }
            else
            {
                File.Copy(
                    Fixture(repo._pairs.GetValueOrDefault(id, repo.Pair), CandidatePdf), pdfOutPath, overwrite: true);
            }

            return Task.FromResult(
                new AdapterResult(0, EngineName, EngineVersion, null, string.Empty)
                {
                    Report = repo.ReportOf.TryGetValue(id, out CompatReportFacts? own)
                        ? own
                        : repo.Report,
                });
        }
    }
}
