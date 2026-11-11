namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8's acceptance sentence, read as a claim about this tree rather than as a plan: "every
/// fixture is emitted twice in CI and byte-compared; the corpus sample is emitted on linux-x64 and
/// win-x64 (osx-arm64 added M4) and cross-compared." Neither half is claimed here yet, and this
/// file is what says so.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a gate rather than a memo.</b> That sentence is a standing scoreboard row ("Determinism
/// proof") whose bar is two consecutive clean nightly runs in the final week, and a row reported
/// green off a sentence nobody re-checked is the failure this file exists to make impossible.
/// Every assertion below pins an <em>absence</em>, so none of them can report progress that has not
/// happened, and each names what to write when it fires. RE-906 is the tracker key for the corpus
/// half.
/// </para>
/// <para>
/// <b>What IS pinned today, so that this file is not read as saying "no determinism work exists".</b>
/// FS-07 §8.4's cross-OS guarantee is live one layer down: <see cref="Fs07FlateDeterminismTests"/>
/// commits the compressed length and SHA-256 of every buffer the encoder sees, and the Windows gate
/// and the Ubuntu leg (<c>tools/linux-gate/linux-gate.ps1 engine</c>) assert against those same
/// constants — one number read on both platforms, which is what makes it a cross-compare instead of
/// two runs agreeing with themselves. <see cref="ClipNestingFixtureTests"/> plays one fixture twice
/// and compares the bytes of the content stream. Both are real. Neither is §8's sentence, which is
/// about whole documents and about the corpus.
/// </para>
/// <para>
/// <b>The three things missing, none of them this front's to land.</b> There is no
/// <see cref="IPdfEmitter"/> implementation — <c>Directory.Packages.props</c> pins PDFsharp for
/// ADR-001's M1 emitter and states in its own comment that "nothing in the tree references PDFsharp
/// yet" — so no fixture can be emitted <em>as a document</em> at all, and the first half of the
/// sentence is unreachable rather than merely unwritten. There is no corpus: FS-13 §1.1 keeps it in
/// a private Azure Blob container, <c>.gitignore</c> keeps <c>corpus/</c> out of the tree, and
/// FS-13 §1.7 records that the fetch sits behind a disabled workflow, a self-hosted runner and a
/// <c>CORPUS_STORAGE_ACCOUNT</c> that does not exist. And <c>spec/harness-config.yaml</c> defines no
/// <em>sample</em>: which files constitute one is FS-13's to say (§1.2), and two PDF fixtures are
/// not a corpus sample.
/// </para>
/// <para>
/// <b>When one of these reddens, replace it — do not adjust it.</b> A tripwire that has fired is a
/// test asserting a falsehood; <c>Fs01StagedFixtureClosureTests</c> states the rule and why. What
/// replaces it is the compare it was waiting for, in this front's established shape: one committed
/// constant per sampled file, asserted identically on both platforms — the pattern
/// <c>spec/fixtures/TXT/subset-determinism</c>'s README argues for and
/// <see cref="Fs07FlateDeterminismTests"/> already follows, because two runs that each regenerate
/// their own expectation prove nothing about the pair. Weigh FS-13 §1.6 before committing any such
/// constant: a digest of a confidential workbook's render is derived from that file, and §1.6 keeps
/// confidential files out of public CI logs, artefacts and the scoreboard.
/// </para>
/// </remarks>
public sealed class Fs07DoubleRunGateTests
{
    /// <summary>FS-13 §1.2's pins, and the file scope item 1 of the corpus work would edit.</summary>
    private const string HarnessConfig = "spec/harness-config.yaml";

    /// <summary>The workflow directory every leg of §8's acceptance would have to be wired into.</summary>
    private const string Workflows = ".github/workflows";

    /// <summary>The fixture area this assembly owns; §8's first half is a claim about its rows.</summary>
    private const string PdfFixtures = "spec/fixtures/PDF";

    /// <summary>
    /// The corpus half of FS-07 §8's acceptance row, unclaimed. Reddens the day a <c>corpus/</c>
    /// tree can be reached from the repository root.
    /// </summary>
    [Fact]
    public void The_corpus_sample_half_of_the_row_is_not_claimed()
    {
        // The control comes first, because "no corpus/ here" is trivially true of any directory
        // that is not the repository root. The root has to be shown to be this repository's before
        // an absence measured against it says anything at all.
        Assert.True(
            Directory.Exists(SpecFixtures.ResolveRepositoryPath(PdfFixtures)),
            $"The repository root did not resolve to this repository — no {PdfFixtures} under it — "
            + "so nothing this test reports about that root is a statement about the tree.");

        Assert.False(
            Directory.Exists(SpecFixtures.ResolveRepositoryPath("corpus")),
            "A corpus/ tree is reachable. Either the FS-13 corpus front landed, or this is a local "
            + "working copy of it (FS-13 §1.1 puts one exactly there). Both make FS-07 §8's second "
            + "half — the sample emitted on linux-x64 and win-x64 and cross-compared — reachable, "
            + "and it is not written. RE-906 is that work, and this test is what it replaces: see "
            + "this class's remarks for the shape the compare has to take and for FS-13 §1.6, which "
            + "decides whether a sampled file's digest may be committed at all.");

        // And the absence is policy rather than accident. Without this the assertion above would go
        // quiet the moment somebody deleted the ignore rule and committed a tree by hand.
        Assert.Contains("corpus/", SpecFixtures.ReadRepositoryText(".gitignore"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Scope item 1 of the corpus work — a named subset in a committed file — has not been written.
    /// Reddens on the key that would carry it.
    /// </summary>
    [Fact]
    public void The_harness_config_names_no_corpus_sample()
    {
        IReadOnlyList<string> keys = TopLevelKeys(SpecFixtures.ReadRepositoryText(HarnessConfig));

        // Control: the reader understood the file that is actually there. "No sample key" is also
        // what a reader that found no keys at all — moved file, changed indentation, a comment
        // character this scanner does not know — would report.
        foreach (string pin in new[] { "version", "oracle", "fontProfiles", "paths", "referenceDate", "rubric" })
        {
            Assert.True(
                keys.Contains(pin, StringComparer.Ordinal),
                $"{HarnessConfig} no longer declares a top-level '{pin}'. This scanner has stopped "
                + $"reading the file, so its verdict on a sample key is worth nothing — fix the "
                + $"reader, not the count. Keys seen: {string.Join(", ", keys)}");
        }

        string? sample = keys.FirstOrDefault(key => key.Contains("sample", StringComparison.OrdinalIgnoreCase));

        Assert.True(
            sample is null,
            $"{HarnessConfig} now declares '{sample}'. FS-13 §1.2 owns which files constitute the "
            + "corpus sample, and FS-07 §8's acceptance is what consumes it: the emission and the "
            + "cross-compare are RE-906, and this test is what that change replaces.");
    }

    /// <summary>
    /// No workflow publishes a PDF determinism artefact, so no leg of §8 runs in CI today. Reddens
    /// on the first one that does.
    /// </summary>
    [Fact]
    public void No_workflow_publishes_a_pdf_determinism_artefact()
    {
        IReadOnlyList<string> artefacts = UploadedArtefactNames();

        // Control: the scanner reads the two workflows that already upload something. A scanner
        // that had stopped matching would pass this test by finding nothing anywhere.
        foreach (string pin in new[] { "test-results-ubuntu-latest", "corpus-score" })
        {
            Assert.True(
                artefacts.Contains(pin, StringComparer.Ordinal),
                $"The artefact scanner no longer finds '{pin}' under {Workflows}/, so its verdict "
                + $"on a PDF artefact is worth nothing. Names seen: {string.Join(", ", artefacts)}");
        }

        string? emitted = artefacts.FirstOrDefault(name => name.Contains("pdf", StringComparison.OrdinalIgnoreCase));

        Assert.True(
            emitted is null,
            $"A workflow now publishes '{emitted}'. FS-07 §8's acceptance is emission plus a "
            + "comparison, and an artefact alone is neither: state in the same change which job "
            + "emits, which constant both platforms assert against, and what reads them — then "
            + "replace this test with that assertion.");
    }

    /// <summary>
    /// The fixture half of the row is not claimed either: no PDF fixture carries an emitted document
    /// or a digest of one, because nothing in the tree can emit one.
    /// </summary>
    [Fact]
    public void No_pdf_fixture_carries_a_committed_document_digest()
    {
        string[] files =
        [
            .. Directory
                .EnumerateFiles(SpecFixtures.ResolveRepositoryPath(PdfFixtures), "*", SearchOption.AllDirectories)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        // Control: the walk reached real fixtures. An empty or misdirected enumeration reports no
        // digests for the same reason it reports nothing else.
        foreach (string pin in new[] { "input.ir.json", "expected.content.txt" })
        {
            Assert.True(
                files.Contains(pin, StringComparer.Ordinal),
                $"The fixture walk no longer reaches {PdfFixtures}/*/{pin}, so its verdict on a "
                + $"committed digest is worth nothing. Files seen: {string.Join(", ", files)}");
        }

        string? digest = files.FirstOrDefault(name =>
            name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".pdf.sha256", StringComparison.OrdinalIgnoreCase));

        Assert.True(
            digest is null,
            $"A PDF fixture now carries '{digest}'. That means an emitter exists — ADR-001's, behind "
            + "IPdfEmitter — and FS-07 §8's first half ('every fixture is emitted twice in CI and "
            + "byte-compared') became writable for whole documents. Write it, on both platforms "
            + "against the one committed constant, and replace this test with it.");
    }

    /// <summary>
    /// Top-level keys of a YAML document — the lines that start in column 0 and carry a colon.
    /// </summary>
    /// <remarks>
    /// Deliberately not a YAML parser. Nothing here needs values; what the assertions need is
    /// whether a key was declared at the document's top level, and a hand-written scanner over a
    /// hand-written pins file keeps this assembly free of a parser dependency it has no other use
    /// for. The control in each caller is what catches the scanner going blind.
    /// </remarks>
    /// <param name="yaml">The document text.</param>
    /// <returns>The key names, in file order.</returns>
    private static List<string> TopLevelKeys(string yaml)
    {
        List<string> keys = [];

        foreach (string raw in yaml.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] is '#' or '-')
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                keys.Add(line[..colon]);
            }
        }

        return keys;
    }

    /// <summary>
    /// Every artefact name uploaded by any workflow: the <c>name:</c> that follows an
    /// <c>actions/upload-artifact</c> step.
    /// </summary>
    /// <returns>The names, deduplicated and ordered.</returns>
    private static IReadOnlyList<string> UploadedArtefactNames()
    {
        SortedSet<string> names = new(StringComparer.Ordinal);
        string root = SpecFixtures.ResolveRepositoryPath(Workflows);

        foreach (string path in Directory.EnumerateFiles(root, "*.yml"))
        {
            string[] lines = File.ReadAllLines(path);

            for (int index = 0; index < lines.Length; index++)
            {
                if (!lines[index].Contains("actions/upload-artifact", StringComparison.Ordinal))
                {
                    continue;
                }

                // The name is the first `name:` inside the step's `with:` block, which is within a
                // few lines of the `uses:`. Scanning forward a bounded distance keeps this from
                // walking into the next step and claiming its name.
                for (int scan = index + 1; scan < lines.Length && scan <= index + 6; scan++)
                {
                    string line = lines[scan].Trim();
                    if (line.StartsWith("name:", StringComparison.Ordinal))
                    {
                        names.Add(line["name:".Length..].Trim());
                        break;
                    }
                }
            }
        }

        return [.. names];
    }
}
