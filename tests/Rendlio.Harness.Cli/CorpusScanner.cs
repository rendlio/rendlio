namespace Rendlio.Harness.Cli;

/// <summary>The two corpus tiers that carry sidecars — FS-13 §1.1.</summary>
/// <remarks>
/// The unit-fixture tier of §1.1 is deliberately absent: it lives in git under
/// <c>spec/fixtures/</c>, carries no <c>meta.yaml</c>, and is the golden-IR oracle rather than the
/// visual one.
/// </remarks>
internal enum CorpusTier
{
    /// <summary>Blob container <c>corpus-public</c>; local mirror <c>&lt;root&gt;/public/</c>.</summary>
    Public,

    /// <summary>Blob container <c>corpus-confidential</c>; local mirror <c>&lt;root&gt;/confidential/</c>.</summary>
    Confidential,
}

/// <summary>One <c>&lt;id&gt;/</c> directory of a corpus tree — FS-13 §1.2.</summary>
/// <param name="Tier">Which tier it was found in.</param>
/// <param name="DirectoryName">
/// The directory's own name. FS-13 §1.1 makes the blob prefix the file's id, so this is the id the
/// sidecar has to agree with — not a second opinion about it.
/// </param>
/// <param name="Directory">Absolute path of the entry directory.</param>
/// <param name="RelativePath">
/// <c>&lt;tier&gt;/&lt;id&gt;</c>, forward-slashed — how every diagnostic names the entry. Relative
/// to the corpus root rather than to the repo, because a corpus root is legitimately outside the
/// repo (the nightly run fetches one into <c>corpus/</c>, an operator may point at anything), and a
/// diagnostic must not carry a machine path into a CI log.
/// </param>
internal sealed record CorpusEntry(
    CorpusTier Tier,
    string DirectoryName,
    string Directory,
    string RelativePath)
{
    /// <summary>
    /// Whether this entry was found in the registered confidential store rather than in a checkout.
    /// </summary>
    /// <value>
    /// <see langword="true"/> only for an entry under <c>&lt;store&gt;/corpus/</c>, which can only
    /// happen in confidential mode. <see langword="false"/> for every public-tier entry, for every
    /// entry a public run scans, and — the case this field exists for — for an entry under
    /// <c>&lt;paths.corpus&gt;/confidential/</c> on the registered machine.
    /// </value>
    /// <remarks>
    /// <para><strong>It is what makes the refusal one rule rather than two.</strong> The predicate
    /// every consumer applies is "confidential, and not in the store". In public mode there is no
    /// store, so the second half is always true and the predicate reduces to "confidential" — which
    /// is today's behaviour, byte for byte, on every machine that is not the registered one. In
    /// confidential mode it is what keeps a <c>CNF-0001</c> somebody planted in a git checkout
    /// refused under HRN008 while the identically-named entry in the store is scored: the checkout
    /// is not the store, and FS-13 §1.6's confidential paths are the store's.</para>
    /// <para>An <c>init</c> property rather than a positional parameter so that constructing an
    /// entry without naming it means what it says — not in the store — and so the record's shape
    /// stays the four things a diagnostic needs to name an entry.</para>
    /// </remarks>
    internal bool InStore { get; init; }

    /// <summary>The id prefix FS-13 §1.2 gives this tier.</summary>
    internal string RequiredIdPrefix => Tier == CorpusTier.Public
        ? CorpusScanner.PublicIdPrefix
        : CorpusScanner.ConfidentialIdPrefix;

    /// <summary>Absolute path of the sidecar, whether or not it exists.</summary>
    internal string SidecarPath => Path.Combine(Directory, CorpusScanner.SidecarFileName);

    /// <summary>The sidecar, named the way a diagnostic names it.</summary>
    internal string SidecarRelativePath => RelativePath + "/" + CorpusScanner.SidecarFileName;

    /// <summary>Which of §1.2's two workbook spellings this entry directory holds.</summary>
    /// <returns>The one workbook, or the reason there is not exactly one.</returns>
    internal WorkbookLocation LocateWorkbook()
    {
        string[] present = [.. CorpusScanner.WorkbookFileNames
            .Where(name => File.Exists(Path.Combine(Directory, name)))];

        return present.Length == 1
            ? new WorkbookLocation(Path.Combine(Directory, present[0]), present[0], present)
            : new WorkbookLocation(null, CorpusScanner.WorkbookFileNameList, present);
    }
}

/// <summary>
/// Which workbook file an entry directory holds — FS-13 §1.2's layout with §2.2 rule 2's
/// macro-enabled spelling.
/// </summary>
/// <param name="Path">
/// Absolute path of the one workbook, or <see langword="null"/> when the entry holds neither or
/// both. A caller with a null here has nothing to hash and nothing to screen.
/// </param>
/// <param name="Name">
/// The workbook's file name, or both spellings joined, so a diagnostic names what it looked for.
/// </param>
/// <param name="Present">The spellings the directory holds, in <see cref="CorpusScanner.WorkbookFileNames"/> order.</param>
/// <remarks>
/// §1.2's layout block writes <c>workbook.xlsx</c> and §2.2 rule 2 writes <c>workbook.xlsm</c>
/// ("<c>workbook.xlsm</c> files are opened with macros force-disabled"), so both spellings are the
/// FS's. <b>Both at once is a violation</b>: the sidecar records one <c>sha256</c> and one
/// <c>sizeClass</c>, and with two candidate files neither field says which bytes it describes.
/// </remarks>
internal sealed record WorkbookLocation(string? Path, string Name, IReadOnlyList<string> Present)
{
    /// <summary>The entry holds neither spelling.</summary>
    internal bool Missing => Present.Count == 0;

    /// <summary>The entry holds both spellings, so no single file is the workbook.</summary>
    internal bool Ambiguous => Present.Count > 1;
}

/// <summary>
/// Enumerates the entries of a corpus tree in the FS-13 §1.2 layout.
/// </summary>
/// <remarks>
/// <para>An entry is a directory directly under a tier directory, which is what §1.2's layout block
/// and §1.1's <c>prefix &lt;id&gt;/</c> together state. Nothing is inferred from a file's presence: a
/// directory with no <c>workbook.xlsx</c> and a directory with no <c>meta.yaml</c> are both entries,
/// and both are the validator's business to report rather than the scanner's to hide. A scanner that
/// skipped the incomplete ones would make a corpus shrink silently, which is the one outcome worse
/// than a failing run.</para>
/// <para>The same reasoning reaches a <em>file</em> lying directly in a tier directory, which §1.2's
/// layout does not admit: it is named rather than skipped, because a corpus file that arrived one
/// directory level too high is a file nothing measures and nothing reports missing.</para>
/// </remarks>
internal static class CorpusScanner
{
    /// <summary>The tier directory of <see cref="CorpusTier.Public"/>.</summary>
    internal const string PublicTierDirectory = "public";

    /// <summary>The tier directory of <see cref="CorpusTier.Confidential"/>.</summary>
    internal const string ConfidentialTierDirectory = "confidential";

    /// <summary>The id prefix FS-13 §1.2 gives <see cref="CorpusTier.Public"/>.</summary>
    /// <remarks>
    /// Here rather than spelled at each reader, because the tier an id claims and the tier its
    /// directory sits under are the coupling <c>harness validate</c> rule 1 enforces and FS-13 §1.6
    /// rests on — two literals for one prefix is one of them drifting unnoticed.
    /// </remarks>
    internal const string PublicIdPrefix = "PUB";

    /// <summary>The id prefix FS-13 §1.2 gives <see cref="CorpusTier.Confidential"/>.</summary>
    internal const string ConfidentialIdPrefix = "CNF";

    /// <summary>
    /// What every name taken from the registered confidential store opens with, so a diagnostic says
    /// which of the two roots an entry came from.
    /// </summary>
    /// <remarks>
    /// It is not decoration. On the registered machine both roots can hold <c>CNF-0001</c> at once —
    /// one in a git checkout, one in the store — and those are two entries with two verdicts, so
    /// they need two names: a single <c>confidential/CNF-0001</c> for both would make the pair
    /// indistinguishable in a report and would collide in every caller that keys a scan by entry
    /// name. It still carries <c>confidential/</c>, so
    /// <see cref="ConfidentialIsolation.Find"/> reads a store path as a confidential reference
    /// exactly as it reads a checkout one.
    /// </remarks>
    internal const string StorePrefix = "store/";

    /// <summary>The sidecar file name (FS-13 §1.3).</summary>
    internal const string SidecarFileName = "meta.yaml";

    /// <summary>The workbook file name of FS-13 §1.2's layout block.</summary>
    internal const string WorkbookFileName = "workbook.xlsx";

    /// <summary>
    /// The macro-enabled workbook file name. FS-13 §2.2 rule 2 names it — "<c>workbook.xlsm</c>
    /// files are opened with macros force-disabled" — and the §Scope table has <c>.xlsm</c> in
    /// scope, so an entry may carry this instead. It is not an alternative <em>encoding</em> of the
    /// same file: renaming a macro-enabled workbook to <c>.xlsx</c> would leave a package whose
    /// content type and <c>vbaProject.bin</c> part contradict its extension, which is exactly the
    /// byte-for-byte-as-received rule of §1.5 step 3 broken at the file-name level.
    /// </summary>
    internal const string MacroWorkbookFileName = "workbook.xlsm";

    /// <summary>The workbook file names an entry may hold, one of them, in report order.</summary>
    internal static readonly string[] WorkbookFileNames = [WorkbookFileName, MacroWorkbookFileName];

    /// <summary>The two spellings as a diagnostic names them.</summary>
    internal static readonly string WorkbookFileNameList = string.Join(" / ", WorkbookFileNames);

    /// <summary>The tiers, in the order a run reports them.</summary>
    internal static readonly (CorpusTier Tier, string Directory)[] Tiers =
    [
        (CorpusTier.Public, PublicTierDirectory),
        (CorpusTier.Confidential, ConfidentialTierDirectory),
    ];

    /// <summary>Every entry under a corpus root, public tier first, ordinal by id within a tier.</summary>
    /// <param name="corpusRoot">Absolute path of the corpus root — the directory holding the tiers.</param>
    /// <returns>The entries and anything in a tier that is not one. Empty when neither tier exists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="corpusRoot"/> is null.</exception>
    internal static Result Scan(string corpusRoot) => Scan(corpusRoot, storeCorpusRoot: null);

    /// <summary>
    /// Every entry of both roots: a checkout's tiers, and the registered store's confidential tier.
    /// </summary>
    /// <param name="corpusRoot">
    /// Absolute path of the checkout's corpus root — <c>paths.corpus</c>, or whatever
    /// <c>--corpus</c> named. Both of §1.2's tier directories are read under it, exactly as before:
    /// a <c>confidential/</c> directory here is still enumerated, still carries
    /// <see cref="CorpusTier.Confidential"/>, and still gets <see cref="CorpusEntry.InStore"/>
    /// <see langword="false"/> — which is what keeps every consumer refusing it.
    /// </param>
    /// <param name="storeCorpusRoot">
    /// Absolute path of <c>&lt;store&gt;/corpus/</c> in confidential mode, or null. Only its
    /// <c>confidential/</c> tier is read; a <c>public/</c> directory under the store is reported as
    /// stray and never scanned, because a public corpus file has no business in the store and
    /// scanning one would score it out of a tree nothing publishes.
    /// </param>
    /// <returns>The entries and anything in a tier that is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="corpusRoot"/> is null.</exception>
    /// <remarks>
    /// The store's entries come last, so the public tier still leads the report and the order two
    /// hosts see is the same order. Within a tier the ordering is ordinal on the directory name, for
    /// the reason it always was: directory enumeration order is not specified.
    /// </remarks>
    internal static Result Scan(string corpusRoot, string? storeCorpusRoot)
    {
        ArgumentNullException.ThrowIfNull(corpusRoot);

        var entries = new List<CorpusEntry>();
        var strayFiles = new List<string>();

        foreach ((CorpusTier tier, string tierDirectory) in Tiers)
        {
            Collect(
                corpusRoot,
                tier,
                tierDirectory,
                namePrefix: string.Empty,
                inStore: false,
                entries,
                strayFiles);
        }

        if (storeCorpusRoot is not null)
        {
            Collect(
                storeCorpusRoot,
                CorpusTier.Confidential,
                ConfidentialTierDirectory,
                StorePrefix,
                inStore: true,
                entries,
                strayFiles);

            // Named rather than skipped, the same rule a file lying directly in a tier gets: a
            // public corpus file inside the confidential store is a file nothing measures and
            // nothing reports missing, and it sits in the one tree §1.6 will not let a run publish
            // anything out of.
            strayFiles.AddRange(StrayTier(storeCorpusRoot, PublicTierDirectory));
        }

        return new Result(entries, strayFiles);
    }

    /// <summary>Reads one tier directory into the entry and stray lists.</summary>
    /// <param name="corpusRoot">The directory holding the tier.</param>
    /// <param name="tier">Which tier it is.</param>
    /// <param name="tierDirectory">Its directory name.</param>
    /// <param name="namePrefix">
    /// What every name this pass produces opens with, so two roots holding the same id produce two
    /// distinguishable entries rather than one ambiguous name twice. Empty for a checkout.
    /// </param>
    /// <param name="inStore">Whether this root is the registered store.</param>
    /// <param name="entries">Where entries are collected.</param>
    /// <param name="strayFiles">Where anything that is not an entry is collected.</param>
    private static void Collect(
        string corpusRoot,
        CorpusTier tier,
        string tierDirectory,
        string namePrefix,
        bool inStore,
        List<CorpusEntry> entries,
        List<string> strayFiles)
    {
        string absolute = Path.Combine(corpusRoot, tierDirectory);
        if (!Directory.Exists(absolute))
        {
            return;
        }

        // Ordinal, so two hosts — and the two operating systems this repo gates on — report the
        // same corpus in the same order. Directory enumeration order is not specified.
        foreach (string entry in Directory
            .EnumerateDirectories(absolute)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(entry);
            entries.Add(new CorpusEntry(tier, name, entry, namePrefix + tierDirectory + "/" + name)
            {
                InStore = inStore,
            });
        }

        foreach (string file in Directory
            .EnumerateFiles(absolute)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            strayFiles.Add(namePrefix + tierDirectory + "/" + Path.GetFileName(file));
        }
    }

    /// <summary>Everything under a store directory that §1.2 does not put there.</summary>
    /// <param name="storeCorpusRoot">The store's corpus root.</param>
    /// <param name="tierDirectory">The tier directory that has no business being there.</param>
    /// <returns>One name per child, or the directory itself when it is empty.</returns>
    private static IEnumerable<string> StrayTier(string storeCorpusRoot, string tierDirectory)
    {
        string absolute = Path.Combine(storeCorpusRoot, tierDirectory);
        if (!Directory.Exists(absolute))
        {
            yield break;
        }

        string[] children =
        [
            .. Directory
                .EnumerateFileSystemEntries(absolute)
                .OrderBy(Path.GetFileName, StringComparer.Ordinal),
        ];

        if (children.Length == 0)
        {
            // The directory itself: an empty `public/` in the store is still a tier that should not
            // be there, and a scan silent about it would read as a store with nothing stray in it.
            yield return StorePrefix + tierDirectory + "/";
            yield break;
        }

        foreach (string child in children)
        {
            yield return StorePrefix + tierDirectory + "/" + Path.GetFileName(child);
        }
    }

    /// <summary>What one scan of a corpus tree found.</summary>
    /// <param name="Entries">
    /// Every <c>&lt;tier&gt;/&lt;id&gt;/</c> directory, public tier first, ordinal within a tier.
    /// </param>
    /// <param name="StrayFiles">
    /// Files lying directly in a tier directory, named the way a diagnostic names an entry. §1.2's
    /// layout gives a tier <c>&lt;id&gt;/</c> directories and nothing else.
    /// </param>
    internal sealed record Result(
        IReadOnlyList<CorpusEntry> Entries,
        IReadOnlyList<string> StrayFiles);
}
