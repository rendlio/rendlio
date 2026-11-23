namespace Rendlio.Harness.Pipeline;

/// <summary>
/// FS-13 §6.2's adapter contract: the step-1 seam as a competitor benchmark run implements it.
/// </summary>
/// <remarks>
/// <para><strong>One seam, two implementations.</strong> FS-13 §6 rule 1 is explicit that a competitor
/// run is the same corpus, the same oracle and the same §3 steps 2–6, and that "only step 1
/// changes". So this is not a second seam beside <see cref="ICandidateAdapter"/>: it derives from
/// it, the pipeline goes on consuming the base interface and knows nothing about competitors, and
/// the two implementations — the Rendlio Sheets CLI adapter and a competitor's — differ only in what
/// they start. A parallel interface with the same three members would have made §6 rule 1's
/// "unchanged" a claim in prose instead of a fact about the code.</para>
/// <para><strong>§6.2's three members are here unchanged, and they are the base's.</strong> §6.2
/// writes <c>Name</c>, <c>Version</c> and <c>ConvertAsync(xlsxPath, pdfOutPath, ct)</c>;
/// <see cref="ICandidateAdapter"/> declares exactly those, plus the <c>CacheIdentity</c> the raster
/// cache needs. Nothing is restated here that the base already states — a re-declaration would be
/// two copies of one contract, and the copy that drifts is the one nobody compares.</para>
/// <para><strong>What <see cref="ICandidateAdapter.Version"/> means on this side.</strong> The pin:
/// the <c>version</c> the competitor's row in <c>tools/competitors.lock.json</c> carries (FS-13 §6
/// rule 3). That is why <see cref="ReportedVersionAsync"/> exists — the drift check compares two
/// versions and §6.2's three members can only supply one. On the engine under test the same
/// property is what the harness read off the binary it is about to run, because that engine has no
/// pin to disagree with: it is the thing being measured.</para>
/// <para><strong>An implementation is constructed per corpus file, and that is where FS-13 §3
/// step 1's decisions reach it.</strong> §6.2's <c>ConvertAsync</c> carries a workbook and an output
/// path; the culture, the reference date, the font profile and its directory — step 1's four
/// decisions, of which the culture is per file, since it comes from that entry's <c>meta.yaml</c> —
/// are <see cref="CandidateRenderOptions"/>, and construction is the only channel there is. So
/// <c>CompetitorRun.Adapters</c> holds a factory taking the pin and those options, exactly as
/// <see cref="RendlioSheetsCliAdapter"/> takes them, and an adapter is built once from the pin alone
/// for the start-up probe and then once per file to render. An adapter handed only its pin would
/// render a whole corpus under whatever its container defaulted to while the engine's leg rendered
/// each file under its sidecar's — a scoreboard gap produced by the harness rather than by either
/// engine — and could not write an <see cref="ICandidateAdapter.CacheIdentity"/> at all. What a
/// competitor product cannot honour is a comparability limit its adapter's own record must state;
/// being told is not optional.</para>
/// <para><strong>Why the probe is a separate call and not a field of
/// <see cref="AdapterResult"/>.</strong> FS-13 §6 rule 3 puts the check at start-up, and
/// <c>AdapterResult</c> is what one <em>conversion</em> reported — by the time it exists a workbook
/// has already been rendered by a build whose version nobody had checked. A run that discovered the
/// drift afterwards would have measured the wrong build and would have to say so retroactively.
/// </para>
/// <para><strong><see cref="AdapterResult"/> is reused verbatim, and it carries no timing.</strong>
/// Its five members plus <c>FontSubstitutions</c> are what FS-13 §3 step 1 asks any engine to
/// record — "engine version, options, CLI exit code" — and every one of them is answerable by a
/// competitor: an exit code on whatever ladder that product has, the name and version it reports,
/// its canonicalised options where it writes any (null where it does not, exactly as for a Rendlio
/// run that wrote no compat report), and its stderr. Nothing is added for competitors, and in
/// particular no elapsed time: this project contains no clock, a duration is not a fidelity
/// measurement, and §3.1's document has no field for one — a wall-clock number in a record two runs
/// over one corpus must write identically is the one thing that would make them differ.</para>
/// <para><strong>Internal, not public</strong>, for <see cref="ICandidateAdapter"/>'s reason:
/// nothing in this repo packs, so a public surface here would be a contract with no second reader.
/// The <em>shape</em> is what §6.2 fixes.</para>
/// <para><strong>No implementation of this interface exists in this repository, deliberately.</strong>
/// Writing one means obtaining a competitor build, which is an operator step under
/// <c>docs/DEVELOPMENT.md</c> §5 and is gated on FS-13 OPEN-6's legal review. The seam, the pin
/// manifest and the refusals are what is built; the adapters are not. See
/// <c>tests/Rendlio.Harness.Cli/README.md</c> §11.</para>
/// </remarks>
internal interface ICompetitorAdapter : ICandidateAdapter
{
    /// <summary>
    /// Asks the competitor build which version it is, before it is asked to convert anything.
    /// </summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>
    /// The version the build reports about itself — FS-13 HRN009's <c>{actual}</c>, against
    /// <see cref="ICandidateAdapter.Version"/>'s <c>{pinned}</c>.
    /// </returns>
    /// <remarks>
    /// <para>Asynchronous because every distribution FS-13 §6.3 admits answers this out of process:
    /// a <c>docker run … --version</c>, an installed executable, a package's own metadata. A
    /// synchronous signature would have made the one adapter that could answer from memory the
    /// shape of the contract.</para>
    /// <para><strong>Ask the build. Returning <see cref="ICandidateAdapter.Version"/> unasked is not
    /// an implementation of this method.</strong> An adapter that echoes its own pin makes the two
    /// versions equal by construction, so rule 3's check becomes a comparison of a value with itself
    /// and no drift can ever be reported: a container rebuilt under one tag would file a whole corpus
    /// under a pin it no longer matches, silently, which is the outcome the rule exists to prevent.
    /// Every distribution FS-13 §6.3 admits can be asked — that is what the three above are.</para>
    /// <para>The pin is the answer only where a build genuinely offers no way to be interrogated. The
    /// drift check then passes, which is the honest outcome for a build that never disagreed with
    /// anything, and the alternative (a null meaning "unknown") would need a third state in a rule
    /// FS-13 states with two. That is a corner to be recorded in that adapter's own notes, not a
    /// shortcut for one that could have asked.</para>
    /// </remarks>
    public Task<string> ReportedVersionAsync(CancellationToken ct);
}
