using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Emits one <c>spec/fixtures/PDF/</c> fixture into a PDF, with the metadata FS-07 §8 needs and
/// nothing that varies between two runs.
/// </summary>
/// <remarks>
/// <para>
/// <b>One derivation of the metadata, in one place, because the digests depend on it.</b> The
/// cross-platform pins in <c>Fs07DoubleRunGateTests</c> are over whole files, so a second spelling
/// of the emission parameters is a second set of bytes. Everything below is a function of the
/// fixture's own committed content.
/// </para>
/// <para>
/// <b>The document id here is a <em>stand-in</em>, and it is labelled as one.</b> FS-07 §8.2's rule
/// is the first 16 bytes of <c>SHA-256(inputBytes ‖ canonicalizedOptionsJson)</c>, and §8.2 says
/// twice over that this front neither computes that digest nor needs its definition:
/// <see cref="PdfDocMeta"/> is <em>handed</em> the finished bytes, the canonicalization is FS-10
/// §7.1's and <c>src/Rendlio.Engine/CanonicalOptions.cs</c> is its only implementation. So these
/// tests hand over a value they can state — the first 16 bytes of the fixture's own
/// <c>meta.sourceSha256</c> — which is deterministic, differs per fixture, and is not a
/// re-implementation of anything. The fixture README says the same thing about the half of FS-07's
/// fixture-table row this front cannot meet.
/// </para>
/// <para>
/// <b>No clock and no entropy source, and that is the point rather than the convenience.</b> FS-07
/// §8.6 makes real timestamps and a crypto-random id the <em>only</em> two differences
/// non-deterministic mode has, and both arrive from the boundary — so the deterministic emission
/// below hands over <see cref="PdfDates.DeterministicInstant"/> and a content-derived id, and
/// <c>Fs07NonDeterministicModeTests</c> is where the other mode's two injected values come from.
/// </para>
/// </remarks>
internal static class PdfEmission
{
    /// <summary>The <c>spec/fixtures/PDF/</c> subtree the double-run gate discovers.</summary>
    internal const string PdfFixtureArea = "PDF";

    /// <summary>The filename an emitter fixture's display list lives in (REG004's slot).</summary>
    internal const string InputFileName = "input.ir.json";

    /// <summary>The filename a fixture's cross-platform PDF digest lives in.</summary>
    internal const string DigestFileName = "expected.pdf.sha256";

    /// <summary>
    /// The filename a fixture's golden content stream lives in — the operator text of its one page,
    /// derived by the fixture's owner from FS-07 §4's table rather than from the emitter.
    /// </summary>
    internal const string GoldenFileName = "expected.content.txt";

    /// <summary>FS-07 §9's <c>Creator</c>.</summary>
    internal const string Creator = "Rendlio Sheets";

    /// <summary>
    /// FS-07 §9's <c>Producer</c> at the fixtures' pinned engine version — <c>0.0.0</c>, which
    /// FS-08 OPEN-4 pins so a committed input does not churn on every release.
    /// </summary>
    internal const string Producer = "Rendlio Sheets 0.0.0";

    /// <summary>The directory under <c>artifacts/</c> FS-07 §8's double-run evidence is written to.</summary>
    internal const string DeterminismArtifacts = "pdf-determinism";

    /// <summary>
    /// The directory under <c>artifacts/</c> the <see cref="PdfProfile.PdfA2b"/> emission of every
    /// fixture is written to — what <c>tools/verapdf-gate</c> validates.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="DeterminismArtifacts"/> and not a second file beside each document
    /// there: FS-07 §8's evidence is the <em>emitted</em> document, which is the Pdf17 one every
    /// pinned digest is over, and a directory holding two profiles' emissions of one fixture is a
    /// directory in which "the produced PDF" no longer names one file. FS-07 §7's veraPDF row is
    /// over "every PdfA2b fixture", so it gets its own directory and its own artefact.
    /// </remarks>
    internal const string PdfA2bArtifacts = "pdf-a2b";

    /// <summary>Every PDF emitter fixture in the tree, by fixture id, discovered rather than listed.</summary>
    /// <returns>Ids like <c>PDF/clip-nesting</c>, in ordinal order.</returns>
    /// <remarks>
    /// FS-07 §8's acceptance is "every fixture is emitted twice in CI and byte-compared", and a set
    /// that has to be extended by hand is a set that will be short. The kind is keyed on the
    /// filename — the same recogniser <c>Rendlio.Ir.Tests.EmitterFixtureInputTests</c> uses — so a
    /// new fixture directory carrying an <c>input.ir.json</c> is covered by the act of existing.
    /// </remarks>
    internal static IReadOnlyList<string> DiscoverFixtures()
    {
        string area = SpecFixtures.ResolveRepositoryPath("spec/fixtures/" + PdfFixtureArea);
        if (!Directory.Exists(area))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateFiles(area, InputFileName, SearchOption.AllDirectories)
                .Select(path => PdfFixtureArea + "/" + Path.GetFileName(Path.GetDirectoryName(path)!))
                .OrderBy(id => id, StringComparer.Ordinal),
        ];
    }

    /// <summary>Whether a fixture commits a golden content stream beside its input.</summary>
    /// <param name="fixtureId">The fixture id, e.g. <c>PDF/clip-nesting</c>.</param>
    /// <returns><see langword="true"/> when <see cref="GoldenFileName"/> exists in the fixture's directory.</returns>
    internal static bool HasGolden(string fixtureId) =>
        File.Exists(SpecFixtures.ResolveRepositoryPath("spec/fixtures/" + fixtureId + "/" + GoldenFileName));

    /// <summary>Reads one fixture's display list through the canonical reader.</summary>
    /// <param name="fixtureId">The fixture id, e.g. <c>PDF/clip-nesting</c>.</param>
    /// <returns>The document.</returns>
    internal static DocumentIr Input(string fixtureId) =>
        IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(fixtureId + "/" + InputFileName));

    /// <summary>
    /// The deterministic metadata for one fixture: FS-07 §8.1's pinned instant in both dates, and
    /// the stand-in document id this type's remarks describe.
    /// </summary>
    /// <param name="document">The fixture's display list, for its <c>sourceSha256</c>.</param>
    /// <returns>The metadata.</returns>
    internal static PdfDocMeta DeterministicMeta(DocumentIr document) => new(
        document.Meta.Title,
        Producer,
        Creator,
        PdfDates.DeterministicInstant,
        PdfDates.DeterministicInstant,
        DocumentIdFrom(document));

    /// <summary>
    /// The stand-in document id: the first <see cref="PdfDocMeta.DocumentIdLength"/> bytes of the
    /// fixture's committed <c>meta.sourceSha256</c>.
    /// </summary>
    /// <param name="document">The fixture's display list.</param>
    /// <returns>The 16 bytes.</returns>
    internal static byte[] DocumentIdFrom(DocumentIr document) =>
        Convert.FromHexString(document.Meta.SourceSha256)[..PdfDocMeta.DocumentIdLength];

    /// <summary>Plays one fixture into a fresh emitter and returns the file it produced.</summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <returns>The PDF bytes.</returns>
    /// <remarks>
    /// Played with <see cref="PayloadsFor(string, DocumentIr)"/>'s handoff: the fixtures whose
    /// runs are shaped glyphs of a real face are played with that face's real FS-06 §11.6 subset,
    /// every other fixture with the stand-ins.
    /// </remarks>
    internal static byte[] Emit(string fixtureId) => Emit(fixtureId, PdfProfile.Pdf17);

    /// <summary>Plays one fixture into a fresh emitter under one conformance profile.</summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <param name="profile">The profile FS-07 §7's checklist is read against.</param>
    /// <returns>The PDF bytes.</returns>
    /// <remarks>
    /// Every fixture is emittable under either profile, which is not an accident of this helper but
    /// FS-07 §7's shape: the checklist's rows are unconditional in the emitter and the profile
    /// decides exactly one thing, the <c>pdfaid</c> description in the packet. So the veraPDF gate's
    /// "every PdfA2b fixture" is every fixture there is, rather than a subset a marker file would
    /// have to declare — <c>Fs07PdfA2bChecklistTests</c> is where that reading is asserted.
    /// </remarks>
    internal static byte[] Emit(string fixtureId, PdfProfile profile)
    {
        DocumentIr document = Input(fixtureId);
        return Emit(
            document,
            DeterministicMeta(document),
            deterministic: true,
            profile,
            PayloadsFor(fixtureId, document));
    }

    /// <summary>
    /// The FS-06 §11.6 handoff one fixture is played with. The two fixtures whose runs are the
    /// bundled Carlito's shaped glyphs — <c>PDF/min-text</c> and <c>PDF/a2b-notdef-tofu</c> — are
    /// played with the real FS-06 §11.6 handoff committed beside each, read back by
    /// <see cref="MinTextFixture"/> and <see cref="NotdefTofuFixture"/>; the stand-ins retain gid 1
    /// alone and the emitter refuses a glyph outside the retained set rather than drawing it.
    /// <c>PDF/a2b-notdef-tofu</c> would fail on gid 0 in particular, which is the one glyph a
    /// stand-in never carries and the only one that fixture is about. Every other fixture draws
    /// no text and takes <see cref="SpecFixtures.PayloadsFor(DocumentIr)"/>'s stand-ins, whose
    /// members spell the font id so a driver mixing two fonts up is visible.
    /// </summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <param name="document">Its display list.</param>
    /// <returns>The payload lookup <see cref="IrPlayback.Play"/> takes.</returns>
    internal static IReadOnlyDictionary<int, PdfFontPayload> PayloadsFor(string fixtureId, DocumentIr document) =>
        fixtureId switch
        {
            SpecFixtures.MinText => MinTextFixture.Shared.Payloads,
            SpecFixtures.A2bNotdefTofu => NotdefTofuFixture.Shared.Payloads,
            _ => SpecFixtures.PayloadsFor(document),
        };

    /// <summary>Plays one document into a fresh emitter with this type's deterministic metadata.</summary>
    /// <param name="document">The display list.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] Emit(DocumentIr document) =>
        Emit(document, DeterministicMeta(document), deterministic: true);

    /// <summary>Plays one document into a fresh emitter with metadata the caller chose, over the stand-in payloads.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <param name="deterministic">FS-07 §8's mode bit, as <c>IrPlayback.Play</c> would pass it.</param>
    /// <returns>The PDF bytes.</returns>
    /// <remarks>
    /// Played through <see cref="IrPlayback.Play"/> rather than by walking the page here: FS-07 §1's
    /// playback order is what decides which operator lands in which stream and which object is
    /// created when, so a test that walked the document itself would pin the output against its own
    /// walk instead of against the driver the engine uses. The emitter is constructed over the same
    /// document it is then played, which is FS-07 §5's two-pass shape — the table is collected
    /// before the first stream is written — and the only shape <see cref="PdfSharpEmitter"/> offers.
    /// </remarks>
    internal static byte[] Emit(DocumentIr document, PdfDocMeta meta, bool deterministic) =>
        Emit(document, meta, deterministic, SpecFixtures.PayloadsFor(document));

    /// <summary>Plays one document into a fresh emitter with metadata and font payloads the caller chose.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <param name="deterministic">FS-07 §8's mode bit.</param>
    /// <param name="payloads">FS-06 §11.6's handoff per font, keyed by <c>IrFont.Id</c>.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] Emit(
        DocumentIr document,
        PdfDocMeta meta,
        bool deterministic,
        IReadOnlyDictionary<int, PdfFontPayload> payloads) =>
        Emit(document, meta, deterministic, PdfProfile.Pdf17, payloads);

    /// <summary>Plays one document into a fresh emitter with metadata, profile and font payloads the caller chose.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <param name="deterministic">FS-07 §8's mode bit.</param>
    /// <param name="profile">FS-07 §7's conformance profile.</param>
    /// <param name="payloads">FS-06 §11.6's handoff per font, keyed by <c>IrFont.Id</c>.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] Emit(
        DocumentIr document,
        PdfDocMeta meta,
        bool deterministic,
        PdfProfile profile,
        IReadOnlyDictionary<int, PdfFontPayload> payloads)
    {
        using var emitter = new PdfSharpEmitter(document);
        return Play(document, meta, deterministic, profile, emitter, payloads);
    }

    /// <summary>Plays one document into an emitter the caller owns, so it can be read afterwards, over the stand-in payloads.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <param name="deterministic">FS-07 §8's mode bit.</param>
    /// <param name="emitter">The emitter.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] Play(DocumentIr document, PdfDocMeta meta, bool deterministic, PdfSharpEmitter emitter) =>
        Play(document, meta, deterministic, emitter, SpecFixtures.PayloadsFor(document));

    /// <summary>Plays one document into an emitter the caller owns, with the font payloads the caller chose.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <param name="deterministic">FS-07 §8's mode bit.</param>
    /// <param name="emitter">The emitter.</param>
    /// <param name="payloads">FS-06 §11.6's handoff per font, keyed by <c>IrFont.Id</c>.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] Play(
        DocumentIr document,
        PdfDocMeta meta,
        bool deterministic,
        PdfSharpEmitter emitter,
        IReadOnlyDictionary<int, PdfFontPayload> payloads) =>
        Play(document, meta, deterministic, PdfProfile.Pdf17, emitter, payloads);

    /// <summary>Plays one document into an emitter the caller owns, under the profile the caller chose.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <param name="deterministic">FS-07 §8's mode bit.</param>
    /// <param name="profile">FS-07 §7's conformance profile.</param>
    /// <param name="emitter">The emitter.</param>
    /// <param name="payloads">FS-06 §11.6's handoff per font, keyed by <c>IrFont.Id</c>.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] Play(
        DocumentIr document,
        PdfDocMeta meta,
        bool deterministic,
        PdfProfile profile,
        PdfSharpEmitter emitter,
        IReadOnlyDictionary<int, PdfFontPayload> payloads)
    {
        // Deterministic mode is a property of the document in FS-08 §3 and IrPlayback reads it from
        // there, so a test that wants the other mode says so through the IR — which is also the
        // only way the engine can say it.
        DocumentIr played = document with { Meta = document.Meta with { Deterministic = deterministic } };

        return IrPlayback.Play(played, emitter, meta, profile, payloads);
    }

    /// <summary>The lower-case SHA-256 of a buffer, the spelling every pin in this assembly uses.</summary>
    /// <param name="bytes">The buffer.</param>
    /// <returns>64 lower-case hex digits.</returns>
    internal static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>
    /// The committed cross-platform digest for one fixture, or <see langword="null"/> when the
    /// fixture carries none.
    /// </summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <returns>The pinned digest, trimmed, or <see langword="null"/>.</returns>
    internal static string? PinnedDigest(string fixtureId)
    {
        string path = SpecFixtures.ResolveRepositoryPath(
            "spec/fixtures/" + fixtureId + "/" + DigestFileName);

        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    /// <summary>
    /// Where an emitted PDF and its digest are written so CI can upload them and a human can open
    /// them.
    /// </summary>
    /// <returns>The directory, created.</returns>
    /// <remarks>
    /// <para>
    /// <c>artifacts/</c> is git-ignored, so nothing here reaches a commit; FS-07 §8's acceptance
    /// asks for something a nightly run "can be pointed at", and <c>build.yml</c> uploads this
    /// directory.
    /// </para>
    /// <para>
    /// <b>Per target framework, because both halves of this assembly run.</b> The project
    /// multi-targets <c>net8.0;net10.0</c> (FS-07 §8.4's pin needs the lower one) and
    /// <c>dotnet test</c> runs them concurrently, so one shared output directory is two writers on
    /// one path. The framework is a compile-time fact here, which is the only spelling that cannot
    /// be wrong about which assembly wrote the file.
    /// </para>
    /// </remarks>
    internal static string ArtifactDirectory() => ArtifactDirectory(DeterminismArtifacts);

    /// <summary>
    /// One artefact directory under <c>artifacts/</c>, per target framework, created.
    /// </summary>
    /// <param name="kind">The directory under <c>artifacts/</c> — <see cref="DeterminismArtifacts"/> or <see cref="PdfA2bArtifacts"/>.</param>
    /// <returns>The directory, created.</returns>
    internal static string ArtifactDirectory(string kind)
    {
#if NET8_0
        const string Framework = "net8.0";
#else
        const string Framework = "net10.0";
#endif
        string directory = SpecFixtures.ResolveRepositoryPath(
            "artifacts/" + kind + "/" + Framework);

        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>Removes the emissions a previous run left behind in the artefact directory.</summary>
    /// <returns>The directory, with no PDF and no digest in it.</returns>
    /// <remarks>
    /// Nothing between two runs clears <c>artifacts/</c> — <c>dotnet test</c> adds to it — so a
    /// renamed or deleted fixture would leave its PDF there indefinitely. That is two problems and
    /// not one: an assertion about the directory's contents would red for a reason unrelated to the
    /// change that renamed the fixture, and the directory <c>build.yml</c> archives as FS-07 §8's
    /// evidence would carry a file describing a fixture that no longer exists. Only the two
    /// extensions this front writes are removed, so nothing else's artefacts are touched.
    /// </remarks>
    internal static string ClearArtifacts() => ClearArtifacts(DeterminismArtifacts);

    /// <summary>Removes the emissions a previous run left behind in one artefact directory.</summary>
    /// <param name="kind">The directory under <c>artifacts/</c>.</param>
    /// <returns>The directory, with no PDF and no digest in it.</returns>
    internal static string ClearArtifacts(string kind)
    {
        string directory = ArtifactDirectory(kind);

        foreach (string stale in Directory.EnumerateFiles(directory, "*.pdf")
            .Concat(Directory.EnumerateFiles(directory, "*.sha256"))
            .ToArray())
        {
            File.Delete(stale);
        }

        return directory;
    }

    /// <summary>Writes one emitted document and its digest into the artefact directory.</summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <param name="pdf">The bytes.</param>
    /// <returns>The path the PDF was written to.</returns>
    internal static string WriteArtifact(string fixtureId, byte[] pdf) =>
        WriteArtifact(DeterminismArtifacts, fixtureId, pdf);

    /// <summary>Writes one emitted document and its digest into one artefact directory.</summary>
    /// <param name="kind">The directory under <c>artifacts/</c>.</param>
    /// <param name="fixtureId">The fixture id.</param>
    /// <param name="pdf">The bytes.</param>
    /// <returns>The path the PDF was written to.</returns>
    internal static string WriteArtifact(string kind, string fixtureId, byte[] pdf)
    {
        string directory = ArtifactDirectory(kind);
        string name = fixtureId.Replace('/', '-');
        string path = Path.Combine(directory, name + ".pdf");

        File.WriteAllBytes(path, pdf);
        File.WriteAllText(
            Path.Combine(directory, name + ".sha256"),
            string.Create(CultureInfo.InvariantCulture, $"{Sha256(pdf)}  {name}.pdf  {pdf.Length} bytes\n"));

        return path;
    }
}
