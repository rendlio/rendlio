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
/// Four of the five tests below pin an <em>absence</em>, so none of them can report progress that
/// has not happened, and each names what to write when it fires. The fifth pins the sentence itself,
/// because four tripwires anchored to a quotation nothing re-reads would stay green through a
/// rewording of the very row they guard — measured, not supposed. RE-906 is the tracker key for the
/// corpus half.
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
/// <em>sample</em> — nor does anything else in the repository. The word is FS-07's own: it appears
/// in §8's acceptance sentence and in §7's veraPDF CI-gate row ("runs on every PdfA2b fixture and
/// on the corpus sample"), and in neither place is a subset named. The module that would hold the
/// definition does not carry it either — FS-13 §1.2 annotates <c>harness-config.yaml</c> with
/// exactly what that file holds (the oracle build and channel, the active font profiles, the three
/// paths, the fixed reference date, and the rubric version with its signature date) and a sample is
/// not among them. That gap is filed as FS-13's Open-decisions row OPEN-20, which is what the
/// assertions below cite and where a definition belongs. Two PDF fixtures are not a corpus sample
/// standing in for one: FS-13 §1.1 makes authored fixtures the unit tier, a different tier from the
/// corpus, with no duplication between them.
/// </para>
/// <para>
/// <b>Three of the four detectors are keyed on committed content. The first is not, deliberately.</b>
/// A <c>corpus/</c> tree is git-ignored and arrives by blob fetch, so it never lands in a commit at
/// all and no check of tracked content can see one. What that assertion watches for is the day the
/// tree becomes <em>reachable</em>, which is the day the work below becomes possible — and on the
/// operator's own rig, where FS-13 §1.2 puts a local working mirror at exactly <c>corpus/</c>, that
/// day arrives before anything in this repository changes. A red there is the tripwire doing its
/// job on the one machine where a sample can first be defined, not a fault in the tree; its message
/// names both readings. The cost is that this assembly is red on such a machine for reasons no diff
/// explains, which is why the other three are keyed on what is committed. It is keyed on §1.2's two
/// mirror directories, <c>corpus/public</c> and <c>corpus/confidential</c>, and not on <c>corpus/</c>
/// itself: <c>corpus/probe/</c> is the probe tier §1.2 declares beside them — local only, mirrored
/// nowhere and outside §1.1's three corpus tiers — and since RE-925 it holds FS-02's probe inputs
/// (<c>docs/internal/oracle-probes/FS-02-open-1-2-3-5-6-7-8-9.md</c> §4.4), which are seven NUM
/// workbooks and no corpus sample.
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
    /// <summary>The module whose §7 and §8 rows this class is written against.</summary>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>FS-13 §1.2's pins, and the file scope item 1 of the corpus work would edit.</summary>
    private const string HarnessConfig = "spec/harness-config.yaml";

    /// <summary>The workflow directory every leg of §8's acceptance would have to be wired into.</summary>
    private const string Workflows = ".github/workflows";

    /// <summary>The fixture area this assembly owns; §8's first half is a claim about its rows.</summary>
    private const string PdfFixtures = "spec/fixtures/PDF";

    /// <summary>
    /// Every top-level key <see cref="HarnessConfig"/> declares today — the whole set, not a
    /// selection. FS-13 §1.2 annotates the file with the same list in prose.
    /// </summary>
    private static readonly string[] ConfigPins =
        ["version", "oracle", "fontProfiles", "paths", "referenceDate", "rubric"];

    /// <summary>
    /// What a corpus subset would be called below the top level. FS-07 §8 says <em>sample</em> and
    /// this task's description says <em>subset</em>; both are matched, and neither list can be complete,
    /// which is why the top-level arm is a set instead.
    /// </summary>
    private static readonly string[] SampleWords = ["sample", "subset"];

    /// <summary>
    /// What an artefact carrying a leg of §8 would be named for. <c>pdf</c> is this module's word;
    /// <c>determinism</c> is the sentence's own, and the one scope item 3 would reach for in
    /// <c>corpus-nightly.yml</c>, where the run is a corpus run and nothing in its name need say
    /// "pdf" at all. Measured: with <c>pdf</c> alone, an artefact named <c>corpus-determinism</c>
    /// walked past this test. No artefact in the tree matches either word today.
    /// </summary>
    private static readonly string[] ArtefactWords = ["pdf", "determinism"];

    /// <summary>Both spellings GitHub accepts for a workflow file.</summary>
    private static readonly string[] WorkflowExtensions = [".yml", ".yaml"];

    /// <summary>
    /// The two rows of FS-07 this class serves, quoted from the module rather than paraphrased. Both
    /// consume "the corpus sample"; neither defines it, which is what FS-13 OPEN-20 records.
    /// </summary>
    private static readonly (string Section, string Sentence)[] AcceptanceRows =
    [
        (
            "## 8. Determinism",
            "Acceptance: every fixture is emitted twice in CI and byte-compared; the corpus sample "
            + "is emitted on linux-x64 and win-x64 (osx-arm64 added M4) and cross-compared."),
        (
            "## 7. PDF/A-2b conformance checklist",
            "runs on every PdfA2b fixture and on the corpus sample"),
    ];

    /// <summary>
    /// The corpus half of FS-07 §8's acceptance row, unclaimed. Reddens the day a
    /// <c>corpus/public</c> or <c>corpus/confidential</c> tree can be reached from the repository
    /// root.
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

        // The two directories FS-13 §1.2 puts a local mirror at, and not `corpus/` itself: §1.2
        // also declares `corpus/probe/`, the probe tier, which is mirrored nowhere and has held
        // FS-02's probe inputs since RE-925 — seven NUM workbooks and no corpus sample. A detector
        // keyed on the parent
        // fired on them — a red for a reason no diff explains, on every box that regenerates them —
        // while the day it waits for had not come. Keying it on the tiers is what makes it fire on
        // that day and on nothing else.
        foreach (string tier in new[] { "public", "confidential" })
        {
            Assert.False(
                Directory.Exists(Path.Combine(SpecFixtures.ResolveRepositoryPath("corpus"), tier)),
                $"A corpus/{tier} tree is reachable. Either the FS-13 corpus front landed, or this is "
                + "a local working copy of it (FS-13 §1.2 puts one exactly there). Both make FS-07 "
                + "§8's second half — the sample emitted on linux-x64 and win-x64 and cross-compared "
                + "— reachable, and it is not written. RE-906 is that work, and this test is what it "
                + "replaces: see this class's remarks for the shape the compare has to take and for "
                + "FS-13 §1.6, which decides whether a sampled file's digest may be committed at all.");
        }

        // And the absence is policy rather than accident. Without this the assertion above would go
        // quiet the moment somebody deleted the ignore rule and committed a tree by hand.
        //
        // Matched as a whole LINE, because the rule is not the only place those eight characters
        // occur: the block comment above it names `corpus/public`, and the fuzzing block names
        // `spec/fuzz-corpus/`. A whole-file substring test is therefore satisfied by prose and stays
        // green with the rule itself deleted — the one mutation this assertion exists to catch. No
        // control is needed here for once: a reader that went blind returns no lines at all, and
        // that reddens rather than passes.
        string[] ignoreRules =
        [
            .. SpecFixtures.ReadRepositoryText(".gitignore").Split('\n').Select(line => line.TrimEnd('\r')),
        ];

        Assert.True(
            ignoreRules.Contains("corpus/", StringComparer.Ordinal),
            ".gitignore no longer carries `corpus/` as a rule of its own — the two other mentions of "
            + "those characters in that file are prose. Either the corpus tier moved (FS-13 §1.1 "
            + "keeps it in a private Azure Blob container and out of git, and URS SEC-07 is why), or "
            + "a rule was dropped and the absence the assertion above reports has become an accident "
            + "nobody is holding in place.");
    }

    /// <summary>
    /// Scope item 1 of the corpus work — a named subset in a committed file — has not been written.
    /// Reddens on any top-level key the file does not already pin, and on a sample-shaped key at any
    /// depth.
    /// </summary>
    /// <remarks>
    /// The top-level arm is a <em>set</em> rather than a search for a word, because the word is not
    /// knowable in advance: <c>subset</c>, <c>determinismSet</c> and <c>crossOsSet</c> are all the
    /// same work under another name, and a tripwire the natural implementation walks past has failed
    /// at its one job. Pinning the whole set is what the file's own header argues for — "every value
    /// below is a pin whose movement is a reviewed procedure" — and it costs an unrelated key one
    /// line here, in the change that adds it. The nesting arm is the weaker half by necessity: a
    /// <c>sample:</c> under <c>paths:</c> is invisible to a top-level set, so it is caught by name,
    /// and by name only.
    /// </remarks>
    [Fact]
    public void The_harness_config_names_no_corpus_sample()
    {
        string yaml = SpecFixtures.ReadRepositoryText(HarnessConfig);
        IReadOnlyList<string> keys = TopLevelKeys(yaml);

        // Control: the reader understood the file that is actually there. "No sample key" is also
        // what a reader that found no keys at all — moved file, changed indentation, a comment
        // character this scanner does not know — would report.
        foreach (string pin in ConfigPins)
        {
            Assert.True(
                keys.Contains(pin, StringComparer.Ordinal),
                $"{HarnessConfig} no longer declares a top-level '{pin}'. This scanner has stopped "
                + $"reading the file, so its verdict on a sample key is worth nothing — fix the "
                + $"reader, not the count. Keys seen: {string.Join(", ", keys)}");
        }

        string[] added = [.. keys.Except(ConfigPins, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        Assert.True(
            added.Length == 0,
            $"{HarnessConfig} declares top-level keys this file does not pin: {string.Join(", ", added)}. "
            + "If one of them is the corpus sample, that is the definition FS-07 §8's acceptance and "
            + "§7's veraPDF CI gate both consume and neither defines — FS-13 OPEN-20 is the row that "
            + "holds the gap. The emission and the cross-compare are RE-906, and this test is what "
            + "that change replaces: read this class's remarks for the shape the compare has to take "
            + "and for FS-13 §1.6, which decides whether a sampled file's digest may be committed at "
            + "all. If it is something else, add it to this pin in the same change, so what is left "
            + "here still means what it says.");

        string? nested = KeyNames(yaml).FirstOrDefault(key =>
            SampleWords.Any(word => key.Contains(word, StringComparison.OrdinalIgnoreCase)));

        Assert.True(
            nested is null,
            $"{HarnessConfig} declares '{nested}' somewhere below the top level. Nested or not, that "
            + "is scope item 1 of RE-906 — the named subset FS-07 §8's acceptance emits on linux-x64 "
            + "and win-x64 and cross-compares, filed as FS-13 OPEN-20 for want of a definition. Write "
            + "the compare and replace this test with it.");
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

        string? emitted = artefacts.FirstOrDefault(name =>
            ArtefactWords.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)));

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
            $"A PDF fixture now carries '{digest}': a PDF document, or a digest of one, is committed "
            + "under this area for the first time. If an emitter produced it — ADR-001's, behind "
            + "IPdfEmitter — then FS-07 §8's first half ('every fixture is emitted twice in CI and "
            + "byte-compared') became writable for whole documents: write it, on both platforms "
            + "against the one committed constant, and replace this test with it. If something else "
            + "produced it (a veraPDF input, a reference render from the oracle rig), say what in "
            + "the same change and narrow this walk to what stays absent — the emitter is what this "
            + "assertion was reporting on, and a file it cannot account for is a false reading of "
            + "the tree either way.");
    }

    /// <summary>
    /// The requirement itself is still the one this class transcribes: FS-07 §8's acceptance
    /// sentence, and §7's veraPDF row, each still in the section the class cites it from.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every other assertion here pins an absence in the <em>tree</em>. This one pins the
    /// <em>requirement</em>, and without it the four are anchored to a sentence nothing re-reads: the
    /// corpus half could be reworded, narrowed or struck from FS-07 and all four would stay green
    /// while the thing they guard had changed underneath them. Measured before this test existed —
    /// replacing "the corpus sample is emitted on linux-x64 and win-x64" left the class 4/4 green.
    /// </para>
    /// <para>
    /// Matched inside the section rather than anywhere in the file, because the point is that the
    /// sentence is still <em>that row's</em>: a quotation of §8 surviving in a §12 aside or in an
    /// Open-decisions row would be the citation going stale in the way it reads as holding.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_acceptance_rows_this_gate_serves_are_still_what_fs07_says()
    {
        string[] lines = [.. SpecFixtures.ReadRepositoryText(Fs07).Split('\n').Select(line => line.TrimEnd('\r'))];

        foreach ((string section, string sentence) in AcceptanceRows)
        {
            string[] body = [.. Section(lines, section)];

            // Control: the section was found and has prose in it. A heading rename would otherwise
            // report the sentence missing for a reason that has nothing to do with the sentence.
            Assert.True(
                body.Length > 0,
                $"{Fs07} has no '{section}' section, so this test cannot say whether the row it "
                + "holds still reads as this class claims. Fix the slice, not the quotation.");

            Assert.True(
                body.Any(line => line.Contains(sentence, StringComparison.Ordinal)),
                $"{Fs07}'s '{section}' no longer contains: \"{sentence}\". This class — its remarks, "
                + "its four absence assertions and FS-13 OPEN-20, which cites both rows — is written "
                + "against that wording. If the corpus half was reworded, re-quote it here and in the "
                + "remarks in the same change. If it was struck, these tripwires are guarding a "
                + "requirement that no longer exists and belong deleted with it, not re-pointed. "
                + "RE-906 is the tracker key either way.");
        }
    }

    /// <summary>
    /// The body of a markdown section: the lines between a <c>##</c> heading and the next one.
    /// </summary>
    /// <param name="lines">The document's lines.</param>
    /// <param name="heading">The heading line, matched whole.</param>
    /// <returns>The lines under it, empty when the heading is not there.</returns>
    private static IEnumerable<string> Section(string[] lines, string heading)
    {
        int start = Array.FindIndex(lines, line => string.Equals(line, heading, StringComparison.Ordinal));
        if (start < 0)
        {
            yield break;
        }

        for (int index = start + 1; index < lines.Length; index++)
        {
            if (lines[index].StartsWith("## ", StringComparison.Ordinal))
            {
                yield break;
            }

            yield return lines[index];
        }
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
    /// Every key name in a YAML document, at any indent — the token before the first colon on any
    /// line that is not blank, a comment or a sequence entry.
    /// </summary>
    /// <remarks>
    /// The same hand-written scanner as <see cref="TopLevelKeys"/>, with the column-0 condition
    /// dropped, and with the same limits: it does not know a block scalar from a mapping, so a
    /// colon inside a multi-line string value would read as a key. <c>harness-config.yaml</c>
    /// contains none, and a false positive here is a red that names the line rather than a silence.
    /// </remarks>
    /// <param name="yaml">The document text.</param>
    /// <returns>The key names, in file order, including nested ones.</returns>
    private static List<string> KeyNames(string yaml)
    {
        List<string> keys = [];

        foreach (string raw in yaml.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();

            // A sequence entry can itself be a mapping — `- sample: PUB-0001` declares `sample` —
            // so the dash is stripped rather than used to skip the line. Measured before it was:
            // that one shape was invisible to both arms of the caller, and a list of file ids under
            // an already-pinned block is the most natural way to write the very thing this watches
            // for. A scalar entry (`- ms-fonts`) still carries no colon and still adds nothing.
            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                line = line[2..];
            }

            if (line.Length == 0 || line[0] is '#' or '-')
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

        // Both spellings, though every workflow here is `.yml` today: GitHub accepts either, and a
        // `*.yml` glob is a scanner that a new file's extension alone can blind. Measured before it
        // read both: a `.yaml` workflow uploading `pdf-determinism` walked past this test.
        foreach (string path in Directory
            .EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly)
            .Where(candidate => WorkflowExtensions.Contains(
                Path.GetExtension(candidate),
                StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal))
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
