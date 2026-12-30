using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Locates <c>spec/fixtures/</c> and builds the inputs the playback tests need.
/// </summary>
/// <remarks>
/// <para>
/// The contract and its driver create no fixture: a seam and its playback are not a feature
/// occurrence, and every row of FS-07's fixture table belongs to a child that emits something. Their
/// oracle is <c>spec/fixtures/IR/zorder-standard</c>, which already carries all nine ops of FS-08
/// §3.1 laid out in §5 z-order and is already listed against <c>F-PDF-ir-emit</c> — FS-00 §11's
/// "targeted assertions" limb, over a golden that exists.
/// </para>
/// <para>
/// <c>PDF/clip-nesting</c> is the first row this assembly owns rather than borrows, and it is owned
/// because something is now emitted: FS-07 §3's page prefix and the first four rows of §4's operator
/// table. Its input is an emitter fixture's — a hand-authored display list, not a workbook — and its
/// expectation is a golden content stream, which is the part of a PDF FS-07 §2 makes ours.
/// </para>
/// <para>
/// <c>PDF/dash-strokes</c> is the second, and it carries §4's three remaining paint rows —
/// <c>FillPath</c>, <c>StrokePath</c> and <c>Line</c>. The two are deliberately separate rather
/// than one grown fixture: <c>clip-nesting</c>'s subject is the graphics-state stack and this one's
/// is the paint state, and a page that had to show both would have to be read as two fixtures
/// anyway.
/// </para>
/// </remarks>
internal static class SpecFixtures
{
    /// <summary>The golden this front plays: all nine ops, in FS-08 §5 order.</summary>
    internal const string ZOrderStandardGolden = "IR/zorder-standard/expected.ir.json";

    /// <summary>The <c>PDF/clip-nesting</c> fixture, as <c>spec/features.yaml</c> lists it.</summary>
    internal const string ClipNesting = "PDF/clip-nesting";

    /// <summary>Its hand-authored display list (REG004's <c>input.ir.json</c> slot).</summary>
    internal const string ClipNestingInput = ClipNesting + "/input.ir.json";

    /// <summary>Its golden content stream — the operator text of the one page.</summary>
    internal const string ClipNestingGolden = ClipNesting + "/expected.content.txt";

    /// <summary>
    /// The <c>PDF/a2b-verapdf</c> fixture — FS-07's §7 rows 1–10 row, opened here by the row 3
    /// child and completed by its named siblings. Its README states which rows are asserted today.
    /// </summary>
    internal const string A2bVeraPdf = "PDF/a2b-verapdf";

    /// <summary>Its hand-authored display list (REG004's <c>input.ir.json</c> slot).</summary>
    internal const string A2bVeraPdfInput = A2bVeraPdf + "/input.ir.json";

    /// <summary>The golden <c>/OutputIntent</c> dictionary — FS-07 §7 row 3's one array element.</summary>
    internal const string A2bVeraPdfOutputIntentGolden = A2bVeraPdf + "/expected.outputintent.txt";

    /// <summary>The golden <c>/DestOutputProfile</c> stream dictionary — its <c>/N</c>, <c>/Alternate</c>, filter and length.</summary>
    internal const string A2bVeraPdfDestOutputProfileGolden = A2bVeraPdf + "/expected.destoutputprofile.txt";

    /// <summary>
    /// The <c>PDF/a2b-notdef-tofu</c> fixture — FS-07 §7 row 5, the one row
    /// <see cref="A2bVeraPdf"/>'s README used to record as unreached: a page whose runs draw glyphs
    /// no available font covers, which PdfA2b may not reference and draws as outlines instead.
    /// </summary>
    internal const string A2bNotdefTofu = "PDF/a2b-notdef-tofu";

    /// <summary>Its display list — shaped by <c>NotdefTofuRecipe</c> and committed canonical.</summary>
    internal const string A2bNotdefTofuInput = A2bNotdefTofu + "/input.ir.json";

    /// <summary>Its content stream under <see cref="PdfProfile.PdfA2b"/> — the golden row 5's placeholders are read off.</summary>
    internal const string A2bNotdefTofuA2bGolden = A2bNotdefTofu + "/expected.a2b.content.txt";

    /// <summary>Its content stream under <see cref="PdfProfile.Pdf17"/> — the control arm, where gid 0 is shown.</summary>
    internal const string A2bNotdefTofuPdf17Golden = A2bNotdefTofu + "/expected.pdf17.content.txt";

    /// <summary>The vendored profile as committed, so the embedded copy can be checked against the tree's.</summary>
    internal const string BundledIccProfilePath = "src/Rendlio.Render.Pdf/Assets/Icc/sRGB-v2-magic.icc";

    /// <summary>Its provenance manifest, as committed.</summary>
    internal const string BundledIccManifestPath = "src/Rendlio.Render.Pdf/Assets/manifest.json";

    /// <summary>The ADR that records the licence check and the retrieval (FS-00 §5).</summary>
    internal const string BundledIccAdrPath = "docs/adr/016-bundled-srgb-icc-profile.md";

    /// <summary>The <c>PDF/dash-strokes</c> fixture, as <c>spec/features.yaml</c> lists it.</summary>
    internal const string DashStrokes = "PDF/dash-strokes";

    /// <summary>Its hand-authored display list (REG004's <c>input.ir.json</c> slot).</summary>
    internal const string DashStrokesInput = DashStrokes + "/input.ir.json";

    /// <summary>Its golden content stream — the operator text of the one page.</summary>
    internal const string DashStrokesGolden = DashStrokes + "/expected.content.txt";

    /// <summary>The <c>PDF/alpha-extgstate</c> fixture, as <c>spec/features.yaml</c> lists it.</summary>
    internal const string AlphaExtGState = "PDF/alpha-extgstate";

    /// <summary>Its hand-authored display list (REG004's <c>input.ir.json</c> slot).</summary>
    internal const string AlphaExtGStateInput = AlphaExtGState + "/input.ir.json";

    /// <summary>Its golden content stream, with the <c>gs</c> operands of FS-07 §4's rows.</summary>
    internal const string AlphaExtGStateGolden = AlphaExtGState + "/expected.content.txt";

    /// <summary>
    /// Its golden <c>ExtGState</c> table — the resource half of FS-07 §5, which a content stream can
    /// only reference.
    /// </summary>
    internal const string AlphaExtGStateStates = AlphaExtGState + "/expected.extgstates.txt";
    /// <summary>
    /// The <c>PDF/min-text</c> fixture, as <c>spec/features.yaml</c> lists it under
    /// <c>F-PDF-embed-subset</c> and <c>F-PDF-tounicode</c>: FS-07 §4's <c>TextRun</c> row over a
    /// real FS-06 §11 subset of the bundled Carlito, and the first fixture to carry a whole document.
    /// </summary>
    internal const string MinText = "PDF/min-text";

    /// <summary>Its display list — shaped by <c>MinTextFixture</c>'s recipe and committed canonical.</summary>
    internal const string MinTextInput = MinText + "/input.ir.json";

    /// <summary>Its golden content stream — the operator text of the one page, before deflation.</summary>
    internal const string MinTextContentGolden = MinText + "/expected.content.txt";

    /// <summary>Its golden <c>ToUnicode</c> CMap program.</summary>
    internal const string MinTextToUnicodeGolden = MinText + "/expected.tounicode.txt";

    /// <summary>
    /// The emitted document, byte for byte — the constant FS-07 §8's "emitted twice in CI and
    /// byte-compared" is asserted against, and the file <c>tests/Rendlio.Harness</c> extracts with
    /// PdfPig.
    /// </summary>
    internal const string MinTextPdfGolden = MinText + "/expected.pdf";

    /// <summary>
    /// The <c>PNG/pdf-raster-agreement</c> fixture — FS-07's Fixtures row for the one display list
    /// both back-ends draw. It lives under <c>PNG/</c> because that is where FS-07's table names
    /// it, and this assembly owns the vector half of it: <c>tests/Rendlio.Render.Png.Tests</c> owns
    /// the raster half, and the fixture's README says which assertions are live and which wait on
    /// the FS-13 §3 step 2 rasteriser.
    /// </summary>
    internal const string PdfRasterAgreement = "PNG/pdf-raster-agreement";

    /// <summary>Its hand-authored display list (REG004's <c>input.ir.json</c> slot).</summary>
    internal const string PdfRasterAgreementInput = PdfRasterAgreement + "/input.ir.json";

    /// <summary>Its README, the oracle both halves of the fixture transcribe.</summary>
    internal const string PdfRasterAgreementReadme = PdfRasterAgreement + "/README.md";

    private static readonly string RepositoryRoot = LocateRepositoryRoot();

    private static readonly string FixturesRoot = Path.Combine(RepositoryRoot, "spec", "fixtures");

    /// <summary>Reads a fixture file exactly as committed.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] ReadAllBytes(string relativePath) => File.ReadAllBytes(FixturePath(relativePath));

    /// <summary>The absolute path of a fixture file.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixturePath(string relativePath) =>
        Path.Combine(FixturesRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Resolves a path relative to the repository root.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string ResolveRepositoryPath(string relativePath) =>
        Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Reads a repository file as text.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The file text.</returns>
    internal static string ReadRepositoryText(string relativePath) =>
        File.ReadAllText(ResolveRepositoryPath(relativePath));

    /// <summary>Reads a repository file exactly as committed.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] ReadRepositoryBytes(string relativePath) =>
        File.ReadAllBytes(ResolveRepositoryPath(relativePath));

    /// <summary>The <c>IR/zorder-standard</c> document, read through the canonical reader.</summary>
    /// <returns>The parsed document.</returns>
    internal static DocumentIr ZOrderStandard() => IrJson.ReadUtf8(ReadAllBytes(ZOrderStandardGolden));

    /// <summary>
    /// One document's <c>ExtGState</c> table as <c>expected.extgstates.txt</c> spells it: one line
    /// per state, the PDF name then the dictionary, LF-terminated.
    /// </summary>
    /// <remarks>
    /// <b>The layout is this fixture's; the strings are the emitter's.</b> FS-07 §5 says what the
    /// objects are and §8.3 where they sit in the traversal order; <c>PdfSharpEmitter.BeginDoc</c>
    /// is what carries them into a PDF, and <c>Fs07ObjectOrderTests</c> reads those objects back
    /// token for token. Writing the name and the dictionary side by side is what makes §5's whole
    /// claim — count, order, names, operands — reviewable in one text file as well; the separator
    /// and the line break are the only things chosen here, and neither reaches a PDF.
    /// </remarks>
    /// <param name="table">The table, from <c>PdfExtGStateTable.Collect</c>.</param>
    /// <returns>The listing.</returns>
    internal static string ExtGStateListing(PdfExtGStateTable table)
    {
        var text = new System.Text.StringBuilder();
        foreach (PdfExtGState state in table.States)
        {
            text.Append(state.Name).Append(' ').Append(state.DictionaryText).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// The <c>op</c> discriminators of a golden's single page, scanned out of the committed JSON
    /// text rather than out of the parsed document.
    /// </summary>
    /// <remarks>
    /// Reading the tokens independently is what makes the playback assertion an oracle instead of a
    /// tautology: if the reader, the driver and the recorder all agreed on a wrong order, comparing
    /// the recording with the parsed document would still pass. The committed bytes agree with
    /// nothing in this repository.
    /// </remarks>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The <c>op</c> values in file order.</returns>
    internal static IReadOnlyList<string> GoldenOpTokens(string relativePath)
    {
        const string Key = "\"op\": \"";
        List<string> tokens = [];

        foreach (string line in System.Text.Encoding.UTF8.GetString(ReadAllBytes(relativePath)).Split('\n'))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith(Key, StringComparison.Ordinal))
            {
                continue;
            }

            int start = Key.Length;
            int end = trimmed.IndexOf('"', start);
            tokens.Add(trimmed[start..end]);
        }

        return tokens;
    }

    /// <summary>
    /// One distinguishable <see cref="PdfFontPayload"/> per font the document declares, keyed by
    /// <c>IrFont.Id</c> — what <c>Rendlio.Engine</c> wires from FS-06's subsets.
    /// </summary>
    /// <remarks>
    /// The values are derived from the id so that a driver mixing two fonts up is visible: the tag
    /// spells the id, the bytes are the id, and each map's entries and the em are offset by it.
    /// </remarks>
    /// <param name="document">The document whose fonts need payloads.</param>
    /// <returns>The payload lookup.</returns>
    internal static IReadOnlyDictionary<int, PdfFontPayload> PayloadsFor(DocumentIr document)
    {
        Dictionary<int, PdfFontPayload> payloads = [];

        foreach (IrFont font in document.Fonts)
        {
            payloads[font.Id] = PayloadFor(font.Id);
        }

        return payloads;
    }

    /// <summary>A payload whose every member spells the font id it belongs to.</summary>
    /// <param name="fontId">The <c>IrFont.Id</c>.</param>
    /// <returns>The payload.</returns>
    internal static PdfFontPayload PayloadFor(int fontId) => new(
        new byte[] { (byte)fontId, 0x00, 0x01, 0x00 },
        "SUBSE" + (char)('A' + fontId),
        [(ushort)0, (ushort)(fontId + 1)],
        new Dictionary<ushort, string> { [(ushort)(fontId + 1)] = fontId.ToString(CultureInfo.InvariantCulture) },
        new Dictionary<ushort, ushort> { [0] = (ushort)(400 + fontId), [(ushort)(fontId + 1)] = (ushort)(500 + fontId) },
        (ushort)(1000 + fontId),

        // maxp.numGlyphs of the stand-in program: one past the highest gid above, so the CIDSet is
        // exactly as wide as this payload's glyphs and no wider.
        (ushort)(fontId + 2),
            SyntheticStyle.None, SyntheticFont.Facts);

    private static string LocateRepositoryRoot()
    {
        // The repository root is the directory holding spec/features.yaml — the same recogniser
        // tools/gen-features and tests/Rendlio.Ir.Tests/Goldens.cs use, so a moved test binary or a
        // different output tree finds the same root or none at all.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "spec", "features.yaml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "Could not locate the repository root: no spec/features.yaml above " + AppContext.BaseDirectory + ".");
    }
}
