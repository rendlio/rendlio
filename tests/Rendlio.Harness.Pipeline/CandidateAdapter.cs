namespace Rendlio.Harness.Pipeline;

/// <summary>
/// What one candidate render reported about itself — FS-13 §3 step 1's "Record engine version,
/// options, CLI exit code".
/// </summary>
/// <param name="ExitCode">
/// The process exit code, on FS-10 §4's ladder for the Rendlio Sheets CLI and on whatever ladder a
/// competitor has. <see cref="DocumentExpected"/> is the only reading of it this harness takes.
/// </param>
/// <param name="EngineName">
/// The engine that ran, as it names itself. From the compat report's <c>engine.name</c> when there
/// is one, so the record is the engine's own statement rather than the harness's guess about which
/// binary it started.
/// </param>
/// <param name="EngineVersion">The engine version, from the same place.</param>
/// <param name="CanonicalOptionsJson">
/// The run's options as the engine canonicalised them — FS-10 §7.1's <c>canonicalizedOptionsJson</c>,
/// lifted verbatim out of the compat report's <c>options</c> object. Null when no report was
/// written, which is every failure upstream of the report emitter.
/// <para><strong>This is the record, not the cache key.</strong> It carries the resolved
/// <c>fontsDirs</c>, which is an absolute path on the machine that ran — so two runs of one corpus
/// on two runners would produce two different strings for one render. The key uses
/// <see cref="ICandidateAdapter.CacheIdentity"/> instead, which is that identity with the paths
/// taken out.</para>
/// </param>
/// <param name="Diagnostics">
/// Everything the engine wrote to stderr, verbatim. FS-10 §1 reserves stdout for document bytes, so
/// this is the whole of what a human would have seen; a <c>C-RENDER-FAIL</c> finding that could not
/// say what the engine said would not be reproducible in RUBRIC §1.3's sense.
/// </param>
internal sealed record AdapterResult(
    int ExitCode,
    string EngineName,
    string EngineVersion,
    string? CanonicalOptionsJson,
    string Diagnostics)
{
    /// <summary>
    /// FS-10 §4's scripting contract: <c>exit &lt;= 2</c> ⇒ the document exists and is complete per
    /// the report.
    /// </summary>
    /// <value><see langword="true"/> for exit 0, 1 and 2.</value>
    /// <remarks>
    /// FS-10 §4's exit-2 row carries one exception — a <c>--recalculate=strict-v1</c> refusal
    /// produces no document — and it cannot arise here: FS-13 §3 step 1's command line passes no
    /// <c>--recalculate</c>, so <c>auto</c> is in force on every candidate render this harness makes.
    /// Stated rather than left implicit, because the exception is the one thing that would make this
    /// property wrong, and the thing that rules it out is a flag's *absence* from
    /// <see cref="RendlioSheetsCli.Arguments"/> — which is not visible from here.
    /// </remarks>
    internal bool DocumentExpected => ExitCode <= 2;

    /// <summary>
    /// What the run's compat report said, as far as a measurement reads it, or
    /// <see langword="null"/> when the run wrote none.
    /// </summary>
    /// <remarks>
    /// <para><strong>Null and <see cref="CompatReportFacts.Empty"/> are different states, and both
    /// occur.</strong> Null is the set of runs <see cref="CanonicalOptionsJson"/> is null on — a
    /// command line refused before the input was opened (FS-10 §2), a crash, a report that will not
    /// parse, and every adapter with nothing to say about a report at all. Empty is a report that
    /// declared no feature, no substitution and no missing font. RUBRIC §8 reads the two in opposite
    /// directions: an absent <c>features[]</c> entry is a failure, and an absent report is the test
    /// having no subject.</para>
    /// <para>It is a separate field rather than something read back out of
    /// <see cref="CanonicalOptionsJson"/>, because the two are read for opposite reasons: the
    /// options string is the engine's record of a run and is stored verbatim, while this is a
    /// <em>measurement input</em> — FS-13 §3 step 5e turns "a substitution recorded in the compat
    /// report" plus a changed line count into <c>M-FONT-LINES</c>, and RUBRIC §8 turns a missing
    /// <c>features[]</c> entry into <c>HRN012</c>. A pipeline that had to re-parse a raw options
    /// blob for either would be deciding a RUBRIC rule inside a JSON reader.</para>
    /// <para>An init-only property with a default rather than a positional parameter, so that an
    /// adapter which has nothing to say — every competitor adapter, and every fake in a test — says
    /// nothing rather than passing a document it had to invent. The same shape
    /// <see cref="DiffPipelineState.Pairs"/> already uses.</para>
    /// </remarks>
    internal CompatReportFacts? Report { get; init; }

    /// <summary>
    /// FS-09 §2's <c>fonts.substitutions</c>, as the compat report recorded them.
    /// </summary>
    /// <remarks>
    /// Derived from <see cref="Report"/> rather than stored beside it: two fields filled from one
    /// parse are two chances to fill only one. Empty whenever no report was written, which is what
    /// FS-13 §3 step 5e's rule needs — no recorded substitution, so no <c>M-FONT-LINES</c> and no
    /// <c>N-KERN</c> — and is why the distinction <see cref="Report"/> keeps is not needed here.
    /// </remarks>
    internal IReadOnlyList<FontSubstitution> FontSubstitutions => Report?.Substitutions ?? [];
}

/// <summary>
/// FS-13 §3 step 1, as the seam FS-13 §6.2 reuses: the one thing a competitor benchmark run
/// replaces.
/// </summary>
/// <remarks>
/// <para><strong>Why step 1 is an interface and steps 2–6 are not.</strong> FS-13 §6 rule 1 says it
/// outright — "Same corpus, same oracle, same rasterise + score pipeline (§3 steps 2–6); only step
/// 1 changes: the competitor adapter produces <c>candidate.pdf</c>." So the pipeline is written
/// against this and against nothing about the Rendlio Sheets CLI, and a competitor child adds an
/// implementation rather than a branch.</para>
/// <para><strong>Step 1 is also skippable, and that is not the same thing as swappable.</strong>
/// <c>harness rebaseline</c> (FS-13 §2.4, §7) diffs two prepared oracle trees and renders nothing;
/// so does every pair under <c>spec/fixtures/HARNESS/</c>, whose inputs are two committed PDFs
/// (FS-13 §Fixtures). <see cref="DiffPipeline.RunAsync"/> therefore takes the adapter as
/// <see langword="null"/>-able and starts at step 2 when it is absent, rather than requiring a
/// no-op adapter that would have to lie about an exit code it never saw.</para>
/// <para><strong>The shape is FS-13 §6.2's, with one member added.</strong> §6.2 writes
/// <c>Name</c>, <c>Version</c> and <c>ConvertAsync(xlsxPath, pdfOutPath, ct)</c>, and those are
/// here unchanged. <see cref="CacheIdentity"/> is added because the raster cache's key needs the
/// "canonical options" half of FS-13 §3 step 1's <c>(input, options, engine version)</c> in a form
/// that is the same on two machines, and §6.2's three members cannot supply one.</para>
/// <para><strong>Internal, not public.</strong> §6.2 writes <c>public interface</c>; nothing in
/// this repo packs and this assembly has no consumer outside itself, so a public surface here would
/// be a contract with no second reader. The <em>shape</em> is what §6.2 fixes.</para>
/// </remarks>
internal interface ICandidateAdapter
{
    /// <summary>
    /// FS-13 §1.2's name for the engine's own compat report inside a run directory:
    /// <c>report.json</c>, beside <c>candidate.pdf</c> and <c>score.json</c>.
    /// </summary>
    /// <remarks>
    /// <para><strong>On the seam rather than on one adapter, because the name belongs to the
    /// directory and not to an engine.</strong> §1.2 writes the run directory as
    /// <c>&lt;engineVersion&gt;/&lt;profile&gt;/&lt;id&gt;/candidate.pdf, report.json,
    /// score.json</c> — three artefacts of one render — and FS-13 §6 rule 1 keeps everything but
    /// step 1 common to a competitor run, which puts its render in the same layout under its own
    /// <see cref="Version"/>. So there is one name for all of them, and it is this one.</para>
    /// <para><strong>A fixed name, not one derived from the PDF's.</strong> Deriving it (this used
    /// to be <c>Path.ChangeExtension(pdfOutPath, ".report.json")</c>) spells it
    /// <c>candidate.report.json</c>, which §1.2 does not name and no second reader can guess: an
    /// operator following §1.2 to find a run's report, FS-13 §5's aggregation over the run tree, and
    /// §6's adapters would each look for <c>report.json</c> and find nothing. Nothing shares a run
    /// directory with the render, so there is nothing for the PDF's stem to disambiguate.</para>
    /// <para><strong>One render per directory is the invariant it rests on.</strong> §1.2 gives each
    /// <c>&lt;id&gt;</c> its own directory holding one <c>candidate.pdf</c>, so a fixed report name
    /// is unambiguous; two renders aimed at one directory would write one report between them.
    /// <c>ScoreRun</c> creates the directory per (version, profile, id) and renders once into it.</para>
    /// </remarks>
    public const string ReportFileName = "report.json";

    /// <summary>The engine this adapter drives, as the scoreboard names it (FS-13 §3.1 <c>EngineInfo</c>).</summary>
    public string Name { get; }

    /// <summary>
    /// The version this adapter answers for before it has rendered anything — the engine version
    /// FS-13 §1.2's <c>runs/</c> directory is keyed on, and what §3.1's <c>engine.version</c> falls
    /// back to.
    /// </summary>
    /// <remarks>
    /// <para><strong>What it is on each side of the seam.</strong> On the engine under test it is
    /// read off the binary the harness is about to run. On a competitor it is the <em>pin</em> — the
    /// <c>version</c> of that competitor's row in <c>tools/competitors.lock.json</c> — and it is what
    /// <c>score.json</c> records, per FS-13 §6 rule 3.</para>
    /// <para><strong>The <c>HRN009</c> drift check compares this against
    /// <see cref="ICompetitorAdapter.ReportedVersionAsync"/>, and against nothing else.</strong>
    /// FS-13 §6 rule 3 puts that check at adapter start-up, so it is made before any workbook is
    /// rendered, in <c>CompetitorRun.ResolveAsync</c>. <see cref="AdapterResult.EngineVersion"/> is
    /// <em>not</em> the comparand and an adapter must not treat it as one: it is what one
    /// <em>conversion</em> reported, so a check made from it would already have measured a build
    /// nobody had verified — and an adapter whose <c>ReportedVersionAsync</c> merely echoed this
    /// property would make the drift unobservable, which is the one outcome rule 3 exists to
    /// prevent.</para>
    /// <para><strong>On a competitor leg <see cref="AdapterResult.EngineVersion"/> is collected and
    /// deliberately not compared.</strong> <c>ScoreRun.Version</c> reads it only for the engine under
    /// test, where it is the better of two readings of one fact; for a competitor the document has to
    /// carry the pin, or a reader could not tell a rebuilt artefact from a re-pinned one.</para>
    /// </remarks>
    public string Version { get; }

    /// <summary>
    /// Everything about this adapter's configuration that changes the document it produces, in a
    /// form that is identical on every machine.
    /// </summary>
    /// <remarks>
    /// The "canonical options" component of the raster cache key. It must contain no absolute path
    /// and no machine-local value: two runners scoring one corpus have to agree on the key or the
    /// cache is per-machine, and a key that embedded a font directory's path would also make a
    /// developer's cache entry unreadable by CI. It must contain everything else — an option left
    /// out is two different renders sharing one cache entry, which is the one failure a content
    /// key exists to prevent.
    /// </remarks>
    public string CacheIdentity { get; }

    /// <summary>
    /// Renders one workbook to one PDF.
    /// </summary>
    /// <param name="xlsxPath">The workbook.</param>
    /// <param name="pdfOutPath">Where the candidate PDF goes.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What the engine reported about the run.</returns>
    public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct);
}
