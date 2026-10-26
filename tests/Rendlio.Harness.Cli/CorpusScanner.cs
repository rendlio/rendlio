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
    /// <summary>The id prefix FS-13 §1.2 gives this tier.</summary>
    internal string RequiredIdPrefix => Tier == CorpusTier.Public ? "PUB" : "CNF";

    /// <summary>Absolute path of the sidecar, whether or not it exists.</summary>
    internal string SidecarPath => Path.Combine(Directory, CorpusScanner.SidecarFileName);

    /// <summary>Absolute path of the workbook, whether or not it exists.</summary>
    internal string WorkbookPath => Path.Combine(Directory, CorpusScanner.WorkbookFileName);

    /// <summary>The sidecar, named the way a diagnostic names it.</summary>
    internal string SidecarRelativePath => RelativePath + "/" + CorpusScanner.SidecarFileName;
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

    /// <summary>The sidecar file name (FS-13 §1.3).</summary>
    internal const string SidecarFileName = "meta.yaml";

    /// <summary>The workbook file name (FS-13 §1.2).</summary>
    internal const string WorkbookFileName = "workbook.xlsx";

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
    internal static Result Scan(string corpusRoot)
    {
        ArgumentNullException.ThrowIfNull(corpusRoot);

        var entries = new List<CorpusEntry>();
        var strayFiles = new List<string>();

        foreach ((CorpusTier tier, string tierDirectory) in Tiers)
        {
            string absolute = Path.Combine(corpusRoot, tierDirectory);
            if (!Directory.Exists(absolute))
            {
                continue;
            }

            // Ordinal, so two hosts — and the two operating systems this repo gates on — report the
            // same corpus in the same order. Directory enumeration order is not specified.
            foreach (string entry in Directory
                .EnumerateDirectories(absolute)
                .OrderBy(Path.GetFileName, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(entry);
                entries.Add(new CorpusEntry(tier, name, entry, tierDirectory + "/" + name));
            }

            foreach (string file in Directory
                .EnumerateFiles(absolute)
                .OrderBy(Path.GetFileName, StringComparer.Ordinal))
            {
                strayFiles.Add(tierDirectory + "/" + Path.GetFileName(file));
            }
        }

        return new Result(entries, strayFiles);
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
