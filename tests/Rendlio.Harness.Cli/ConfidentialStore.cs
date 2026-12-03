namespace Rendlio.Harness.Cli;

/// <summary>Which of FS-13 §1.6's two worlds a run is in.</summary>
internal enum IsolationMode
{
    /// <summary>
    /// Every artefact this run writes is a public one. The guard is unconditional, which is what it
    /// was for every run before the store was registered.
    /// </summary>
    Public,

    /// <summary>
    /// This machine is the registered confidential store, so a <c>CNF-</c> reference may reach a
    /// verdict and may reach an artefact whose path is inside the store — and nowhere else.
    /// </summary>
    Confidential,
}

/// <summary>
/// The registered confidential store — the one location outside every checkout that FS-13 §1.6's
/// confidential trees hang off.
/// </summary>
/// <param name="Root">
/// Absolute path of the store, as <c>confidentialRunner.store</c> pins it. Rooted, and deliberately
/// outside any repository: the workspace tooling removes worktrees, so a confidential mirror inside one
/// would be deleted with it, and §1.6's KILL clause needs one known location to delete <em>from</em>.
/// </param>
/// <remarks>
/// <para><strong>The layout is a store-rooted mirror of §1.2's public shape</strong>, and that is a
/// deviation from the ruling this implements, recorded here as well as in the FS. The ruling
/// (RE-1156, item 2) writes the confidential run artefacts as <c>runs/confidential/</c>; what is
/// built is <c>&lt;store&gt;/runs/&lt;engineVersion&gt;/&lt;profile&gt;/CNF-nnnn/</c>. Two things
/// follow from mirroring instead: <c>Fs13RunLayoutContractTests</c> stays green, because there is
/// still exactly one run-directory shape in the tree rather than two; and <c>export-benchmarks</c>
/// walks both trees with one reader rather than growing a second traversal for the store. An
/// operator who prefers the ruling's spelling overturns this by moving the pin and the record
/// together — <c>docs/ops/confidential-store.md</c> §1 says so in the same words.</para>
/// <para><strong>Containment is decided by path, not by a flag a caller passes.</strong> The whole
/// point of the conditional guard is that an artefact may carry a <c>CNF-</c> id when, and only
/// when, it is being written inside the store; a boolean argument would let a caller assert that
/// about a path it never looked at.</para>
/// </remarks>
internal sealed record ConfidentialStore(string Root)
{
    /// <summary>The corpus mirror — <c>&lt;store&gt;/corpus/confidential/&lt;id&gt;/</c>.</summary>
    internal const string CorpusDirectory = "corpus";

    /// <summary>
    /// THE confidential legal store of FS-13 §1.3 rule 4 — where the <c>permissionRef</c> of a
    /// <c>kind: confidential</c> sidecar resolves. §1.3 rule 4 asks for presence "in the confidential
    /// legal store" and, until this store was registered, there was no such place for a reference to
    /// resolve against, which is why the rule was presence-only.
    /// </summary>
    internal const string LegalDirectory = "legal";

    /// <summary>
    /// The confidential oracle tree, keyed exactly like the public one:
    /// <c>&lt;store&gt;/oracle/&lt;build&gt;-&lt;channelCode&gt;/</c>. FS-13 <c>OPEN-16</c>'s answer.
    /// </summary>
    internal const string OracleDirectory = "oracle";

    /// <summary>Candidate renders and scores — §1.2's shape, rooted here instead of at the repo.</summary>
    internal const string RunsDirectory = "runs";

    /// <summary>
    /// FS-13 §1.8's local fidelity battery — one directory per run id, holding that run's ledger,
    /// plan, oracle exports, per-profile scores and aggregate.
    /// </summary>
    /// <remarks>
    /// Under the store and nowhere else, which is the whole of §1.8's licence position: the
    /// population is third-party workbooks with no redistribution licence, or the operator's own
    /// business data, and the only artefact of a run that may leave is the aggregate — counts, with
    /// <c>BatteryLeakGuard</c> between them and the disk.
    /// </remarks>
    internal const string BatteryDirectory = "battery";

    /// <summary>The directory holding the corpus tiers — what <see cref="CorpusScanner"/> is given.</summary>
    internal string Corpus => Path.Combine(Root, CorpusDirectory);

    /// <summary>The confidential legal store.</summary>
    internal string Legal => Path.Combine(Root, LegalDirectory);

    /// <summary>The oracle root, keyed by baseline under it.</summary>
    internal string Oracle => Path.Combine(Root, OracleDirectory);

    /// <summary>The run root, keyed by engine version under it.</summary>
    internal string Runs => Path.Combine(Root, RunsDirectory);

    /// <summary>The battery root, keyed by FS-13 §1.8 run id under it.</summary>
    internal string Battery => Path.Combine(Root, BatteryDirectory);

    /// <summary>Whether a path lies inside the store.</summary>
    /// <param name="path">The path, as a command line or a composition gave it.</param>
    /// <returns><see langword="true"/> when the store contains it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <remarks>
    /// <para>Compared after <see cref="Path.GetFullPath(string)"/> on both sides, so a relative
    /// <c>--report</c> and a <c>..</c> that climbs back in are answered by where the file would
    /// actually land rather than by how it was spelled. The comparison itself is the platform's,
    /// because <see cref="Path.GetRelativePath(string, string)"/> is: case-insensitive on Windows,
    /// case-sensitive on Unix. That is the correct answer on each, and for one reason rather than
    /// two — the question is whether two spellings name the same file, and the file system is what
    /// decides that. On Windows, refusing <c>c:\store\r.json</c> against a store spelled
    /// <c>C:\store</c> would refuse a path that IS inside the store; on Unix, admitting
    /// <c>/srv/Store/r.json</c> against <c>/srv/store</c> would admit one that is not. The
    /// registered machine is a Windows workstation today, so the first case is the live one; the
    /// second is not hypothetical, because this suite drives confidential mode on Linux CI.</para>
    /// <para>Symbolic links are not resolved, for the reason
    /// <see cref="RepoLocator.TryResolveInside"/> gives: following them would make the verdict depend
    /// on the checkout rather than on the bytes under review.</para>
    /// </remarks>
    internal bool Contains(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string root;
        string candidate;
        try
        {
            root = Path.GetFullPath(Root);
            candidate = Path.GetFullPath(path);
        }
        catch (ArgumentException)
        {
            // An embedded NUL or a character the platform refuses. Not inside the store: a path the
            // platform will not resolve is not one this guard may vouch for.
            return false;
        }
        catch (IOException)
        {
            // PathTooLongException.
            return false;
        }

        string back = Path.GetRelativePath(root, candidate).Replace('\\', '/');
        return !Path.IsPathRooted(back)
            && back != ".."
            && !back.StartsWith("../", StringComparison.Ordinal);
    }
}

/// <summary>
/// What FS-13 §1.6 permits this run — the mode, and the store when there is one.
/// </summary>
/// <param name="Mode">Which world the run is in.</param>
/// <param name="Store">The registered store, or null in public mode.</param>
/// <remarks>
/// Built once, at dispatch, from the machine name and the config pin, and passed down. It is the
/// answer to FS-13 <c>OPEN-15</c>'s "if a run can be told which it is": a run now can be, so the
/// guard is conditional rather than unconditional.
/// </remarks>
internal sealed record IsolationPolicy(IsolationMode Mode, ConfidentialStore? Store)
{
    /// <summary>
    /// The policy every run had before a store was registered, and the one every run that is not on
    /// the registered machine still has.
    /// </summary>
    internal static IsolationPolicy Public { get; } = new(IsolationMode.Public, Store: null);

    /// <summary>Whether this run is on the registered confidential machine.</summary>
    internal bool IsConfidential => Mode == IsolationMode.Confidential;

    /// <summary>
    /// Whether a <c>CNF-</c> reference may be written to an artefact at this path.
    /// </summary>
    /// <param name="path">Where the artefact is about to be written.</param>
    /// <returns><see langword="true"/> when §1.6 permits it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal bool AdmitsArtefactAt(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Store is not null && Store.Contains(path);
    }

    /// <summary>
    /// The confidential legal store whose documents vouch for this entry's evidence, or
    /// <see langword="null"/> when this run may resolve nothing of this entry's there.
    /// </summary>
    /// <param name="entry">The entry whose <c>source.permissionRef</c> is under check.</param>
    /// <returns>
    /// <c>&lt;store&gt;/legal/</c> for an entry of the registered store's confidential tier; null
    /// for every other entry, and for every entry on a machine that is not the registered one.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    /// <remarks>
    /// <para><strong>The other half of the conditional guard.</strong>
    /// <see cref="AdmitsArtefactAt"/> answers by destination — may this PATH carry a <c>CNF-</c> id
    /// — and this answers by subject: is this ENTRY one the store speaks for. FS-13 §1.3 rule 4 is
    /// asked by two verbs, <c>validate</c> and <c>intake</c>, and it is one rule, so the predicate
    /// is written once here instead of composed at each. Composed at each it was two:
    /// <c>entry.InStore &amp;&amp; Store is not null</c> against <c>Store is not null</c>, which
    /// reach opposite verdicts on one sidecar.</para>
    /// <para><strong>Why the entry and not merely the store.</strong> An entry sitting in a git
    /// CHECKOUT is never the confidential tier on any machine (§1.2's amendment), so resolving its
    /// evidence inside <c>&lt;store&gt;/legal/</c> would make the verdict on a checkout depend on a
    /// tree it has no relationship to — it could pass because some store entry's grant happens to be
    /// filed under the name it declares — and, when it failed, the diagnostic would tell an operator
    /// to put a checkout entry's evidence into the store, which is advice to keep the file where it
    /// may not be. The tier does not settle it either: nothing in §1.3 ties a tier to a source kind
    /// — rule 1 reads the id's prefix and rule 4 reads the kind — so a public-tier entry declaring
    /// <c>source.kind: confidential</c> validates and reaches rule 4 from outside the store. It
    /// falls through to the presence-only check, which is all rule 4 could ask before RE-1274 and
    /// all it can ask of a tree this run may not read evidence for.</para>
    /// </remarks>
    internal string? LegalStoreFor(CorpusEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // `?.` rather than the scan's invariant restated: `InStore` is only ever set under a
        // resolved store, so this cannot be null in practice, and saying so with `!` would buy a
        // suppression for nothing.
        return entry.InStore ? Store?.Legal : null;
    }
}

/// <summary>
/// Decides, once per invocation, whether this machine is the registered confidential store — FS-13
/// §1.6 as amended, and FS-13 <c>OPEN-5</c>'s sign-off for the workstation.
/// </summary>
/// <remarks>
/// <para><strong>The machine name is a machine fact, not a clock.</strong> This project contains no
/// clock, no network and no randomness, so that two runs over one corpus write identical bytes
/// (<c>Program</c>'s remarks). A machine's name is none of those three: it is constant for the
/// lifetime of the machine, it is the same value <c>RigMachineState.Machine</c> and
/// <c>oracle-runner rig-state</c> print into <c>docs/ops/oracle-rig.md</c> §1, and two runs on one
/// machine read it identically. What it does make a run is machine-<em>dependent</em>, which is
/// exactly the property FS-13 §1.6 now turns on — so it is read at the process entry point and
/// passed in from there, never read again further down.</para>
/// <para><strong>A run that was given no machine name is a public one.</strong> That is the
/// in-process arrangement the suites use: every test that does not name a machine gets today's
/// behaviour on every box, including the registered one, so the public-mode assertions are the same
/// assertions on the operator's machine and on Linux CI. It is not the silent fall-back §1.6
/// forbids — that one is about a <em>config</em> that names a machine and a store that is not there,
/// which is <see cref="Resolve"/>'s error below. Fail-closed either way: public mode is the
/// stricter of the two.</para>
/// </remarks>
internal static class ConfidentialRunnerMode
{
    /// <summary>What one mode resolution decided.</summary>
    /// <param name="Policy">The policy, or null when the configuration is in error.</param>
    /// <param name="Error">
    /// The reason there is no policy, ready for stderr. An infrastructure error (FS-13 §4.2 exit 2):
    /// nothing was judged.
    /// </param>
    /// <param name="Notice">
    /// The one line a confidential run prints to stderr before it does anything, or null. It names
    /// the store, so an operator reading a log knows which world the run was in without inferring it
    /// from what the run did or did not refuse.
    /// </param>
    internal sealed record Resolution(IsolationPolicy? Policy, string? Error, string? Notice);

    /// <summary>The record an operator is sent to when a store is named but not there.</summary>
    internal const string RecordPath = "docs/ops/confidential-store.md";

    /// <summary>Resolves the mode for one invocation.</summary>
    /// <param name="pin">The <c>confidentialRunner</c> block, or null when the file declares none.</param>
    /// <param name="machineName">
    /// This machine's name, or null when the caller named no machine — see the class remarks.
    /// </param>
    /// <param name="tool">The tool name a diagnostic opens with: <c>harness</c> or <c>oracle-runner</c>.</param>
    /// <returns>The policy, or the reason there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tool"/> is null.</exception>
    internal static Resolution Resolve(ConfidentialRunnerPin? pin, string? machineName, string tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        if (pin is null || machineName is null)
        {
            return new Resolution(IsolationPolicy.Public, Error: null, Notice: null);
        }

        // OrdinalIgnoreCase, and the exception to this repo's ordinal default is deliberate: a
        // NetBIOS computer name is case-insensitive by definition (it is stored upper-cased and
        // compared without case), so `dev-pc` and `DEV-PC` are one machine. An
        // ordinal comparison here would put the registered machine into public mode on the strength
        // of how somebody typed its name into the pin — a silent demotion, which is the one outcome
        // §1.6's amendment forbids.
        if (!string.Equals(machineName, pin.Machine, StringComparison.OrdinalIgnoreCase))
        {
            return new Resolution(IsolationPolicy.Public, Error: null, Notice: null);
        }

        // A pin the platform will not resolve at all — an embedded NUL, a character this file
        // system refuses, or a path over its length limit. `Contains` already catches exactly these
        // two for exactly this reason; unhandled here they would leave the run as a stack trace
        // under exit 2, which reports an unreadable pin as though the harness had broken. It is a
        // config error and it is said as one, next to the refusal below: the operator's remedy is
        // the same either way — fix the pin, or move the pin and the record together.
        string root;
        try
        {
            root = Path.GetFullPath(pin.Store);
        }
        catch (ArgumentException)
        {
            return Unresolvable(pin, tool);
        }
        catch (IOException)
        {
            // PathTooLongException.
            return Unresolvable(pin, tool);
        }

        if (!Directory.Exists(root))
        {
            // NEVER a silent fall-back to public mode. Public mode is the stricter of the two, so
            // falling back would fail closed — and that is exactly why it must not happen quietly:
            // on the registered machine the confidential tier would simply stop being there, every
            // CNF- entry would be refused under HRN008, and the corpus would appear to have shrunk
            // for a reason no diagnostic named. A corpus that shrinks silently is the one outcome
            // this front refuses everywhere else too (CorpusScanner's remarks).
            return new Resolution(
                Policy: null,
                Error: tool + ": " + RepoLocator.ConfigRelativePath + " registers this machine ('"
                    + pin.Machine + "') as the confidential store, and there is no store at '"
                    + pin.Store.Replace('\\', '/') + "'. FS-13 §1.6 has no fall-back here: a run on"
                    + " the registered machine with no store would refuse every confidential entry"
                    + " as though the corpus had shrunk. Create it, or move the pin and "
                    + RecordPath + " §1 together.",
                Notice: null);
        }

        var store = new ConfidentialStore(root);
        return new Resolution(
            new IsolationPolicy(IsolationMode.Confidential, store),
            Error: null,
            Notice: tool + ": confidential-runner mode: this machine is the registered confidential"
                + " store (" + RecordPath + "), rooted at '" + root.Replace('\\', '/') + "'.");
    }

    /// <summary>The config error for a store pin this platform will not resolve into a path.</summary>
    /// <param name="pin">The block that named it.</param>
    /// <param name="tool">The tool name the diagnostic opens with.</param>
    /// <returns>A resolution with no policy and the reason there is not one.</returns>
    private static Resolution Unresolvable(ConfidentialRunnerPin pin, string tool) =>
        new(
            Policy: null,
            Error: tool + ": " + RepoLocator.ConfigRelativePath + " registers this machine ('"
                + pin.Machine + "') as the confidential store, and its store path '"
                + pin.Store.Replace('\\', '/') + "' is not one this platform can resolve. FS-13 §1.6"
                + " has no fall-back here: a run on the registered machine with no store would"
                + " refuse every confidential entry as though the corpus had shrunk. Fix the pin, or"
                + " move the pin and " + RecordPath + " §1 together.",
            Notice: null);
}
