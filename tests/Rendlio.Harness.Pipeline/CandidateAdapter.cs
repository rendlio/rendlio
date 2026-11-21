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
    /// <c>--recalculate</c>, so <c>off</c> is in force on every candidate render this harness makes.
    /// Stated rather than left implicit, because the exception is the one thing that would make this
    /// property wrong, and the thing that rules it out is a flag's *absence* from
    /// <see cref="RendlioSheetsCli.Arguments"/> — which is not visible from here.
    /// </remarks>
    internal bool DocumentExpected => ExitCode <= 2;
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
    /// <summary>The engine this adapter drives, as the scoreboard names it (FS-13 §3.1 <c>EngineInfo</c>).</summary>
    public string Name { get; }

    /// <summary>
    /// The version this adapter is pinned to. FS-13 §6 rule 3 makes a runtime disagreement with
    /// <see cref="AdapterResult.EngineVersion"/> an <c>HRN009</c>; that check belongs to the
    /// competitor child, and this property is the "pinned" half it will compare against.
    /// </summary>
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
