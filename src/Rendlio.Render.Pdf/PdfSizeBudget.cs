using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §12's size budget: the one rule this front applies to the bytes
/// <see cref="IPdfEmitter.EndDoc"/> handed back, rather than to the document that was played into it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule, verbatim.</b> After <c>EndDoc</c>, a PDF longer than
/// <see cref="BudgetBytes"/> raises W7001 once, with the actual size. §12 is explicit about what it
/// is not: "the file is still written … the budget is a report entry, never a refusal to emit". So
/// <see cref="Record"/> throws nothing, deletes nothing, truncates nothing and returns nothing — the
/// only thing that changes is the report, and the caller goes on to write exactly the bytes it was
/// given.
/// </para>
/// <para>
/// <b>Why it lives beside the seam and not inside it.</b> FS-07 §12 measures "the <c>byte[]</c>
/// <c>EndDoc</c> returned", and FS-07's ownership clause says this front "hands over bytes and
/// writes no file" — the write is FS-12 §10's <c>PartialOutputScope</c>, driven by
/// <c>Rendlio.Engine</c>. That splits cleanly: the threshold, the code, the wording and the
/// once-ness are FS-07's and are here; the <c>FileStream</c> is not and is not. It is deliberately
/// <em>not</em> folded into <see cref="IrPlayback.Play"/>: §1's playback contract is IR → emitter
/// calls, ADR-001 requires a second implementation of that seam to be writable against nothing above
/// stage 6, and a driver that also reported would make the seam's one job two.
/// </para>
/// <para>
/// <b>Once, and structurally so.</b> The measurement is over the finished document, so there is no
/// per-page and no per-op path this could be reached from — a page count of one and a page count of
/// four produce the same single entry. <c>SizeBudgetFixtureTests</c> is what states that as a fact
/// rather than as a reading of this comment: it plays an eight-page, 824,000-op document through the
/// real seam and asserts one warning.
/// </para>
/// <para>
/// <b>Exit code.</b> Nothing here touches it. A recorded warning reaches
/// <see cref="ReportStatusLadder.Resolve"/> like any other and the ladder decides; §12's parenthesis
/// ("exit code unaffected — warnings map to exit 1 … only via the normal warning rules") is a
/// statement that this clause adds no rung of its own, which is why no exit code is written down
/// here or asserted as a literal anywhere in the tests.
/// </para>
/// <para>
/// <b>The first caller in <c>src/</c> landed with RE-989</b>, and this paragraph used to say there
/// was none. It is <c>Rendlio.Engine</c>'s <c>WorkbookConversion</c>, inside its <c>Render</c>
/// stage, on the bytes <see cref="IPdfEmitter.EndDoc"/> returned and before they reach FS-12 §10's
/// scope — which is the site §12 names ("after <c>EndDoc</c>") and the one FS-07 OPEN-18's
/// discovery column called the separable second half of that row. The caller was missing for as
/// long as nothing composed layout and emit; that composition now exists at the engine level.
/// </para>
/// <para>
/// <b>What that caller does not do is give §12 its end-to-end arm, and OPEN-18 is unchanged.</b>
/// The wiring is exercised on every conversion, but a document large enough to <em>cross</em> the
/// budget through <see cref="PdfSharpEmitter"/> is still unaffordable: §8.4 deflates every content
/// stream, so the operator route costs about five times <c>spec/fixtures/PDF/size-budget</c>'s
/// 824,000 ops, and the row's ruling — that the arm waits for the incompressible input
/// <c>F-PDF-images</c> brings — rests on that arithmetic rather than on the absence of a call site.
/// The CLI reaches the same call site as of RE-992 — <c>rendlio sheets convert</c> now drives that
/// composition — so the budget is recorded for every user-facing conversion too, and the arm that is
/// still missing is a large enough <em>document</em> rather than a caller.
/// </para>
/// </remarks>
public static class PdfSizeBudget
{
    /// <summary>
    /// FS-07 §12's budget in bytes — 50 MB, binary, which is what §12's own parenthesis spells out
    /// as 52,428,800. A document of exactly this length is <em>within</em> budget: §12 says
    /// "exceeds", so the comparison is strict.
    /// </summary>
    public const int BudgetBytes = 52_428_800;

    /// <summary>
    /// Bytes in the megabyte §12 counts in. Derived from <see cref="BudgetBytes"/> being exactly
    /// 50 of them — the pair is what makes "50 MB" and "52,428,800 bytes" one number rather than
    /// two, and <c>PdfSizeBudgetTests</c> pins the arithmetic in both directions.
    /// </summary>
    internal const int BytesPerMegabyte = 1024 * 1024;

    /// <summary>
    /// Decimal places the <c>{sizeMB}</c> operand carries, and the quantum the size is rounded
    /// <em>up</em> to. FS-07 states neither; see <see cref="Megabytes"/> and FS-07 OPEN-12.
    /// </summary>
    internal const int MessageDecimals = 1;

    /// <summary>
    /// The <c>objectId</c> the one occurrence carries: the emitted document, which is the only thing
    /// this front produces and the only thing the budget is about.
    /// </summary>
    /// <remarks>
    /// FS-09 §2 requires a location to have at least one non-null component and the budget has no
    /// sheet and no cell — it is a property of the whole artefact — so this is FS-01 OPEN-12's
    /// reading of the location model (an <c>objectId</c> naming the part a part-level finding is
    /// about) applied to an output artefact instead of an input part. The precedent is
    /// <c>F-REC-stale-detect</c>, which pairs a location-free warning with a one-occurrence entry
    /// whose <c>objectId</c> names the evidence.
    /// </remarks>
    internal const string OutputObjectId = "pdf";

    /// <summary>
    /// 10 to the power of <see cref="MessageDecimals"/> — the multiplier the ceiling is taken on.
    /// Derived rather than written as a second literal, so a change to the number of places cannot
    /// leave the rounding at the old quantum.
    /// </summary>
    private static readonly decimal MessageQuantum = Power10(MessageDecimals);

    /// <summary>
    /// Applies FS-07 §12 to one emitted document: records W7001 once when the bytes exceed
    /// <see cref="BudgetBytes"/>, and leaves them otherwise untouched.
    /// </summary>
    /// <param name="pdf">
    /// The bytes <see cref="IPdfEmitter.EndDoc"/> returned. Taken as the bytes rather than as a
    /// length so that the thing measured is the thing written: a caller that passed a count could
    /// pass the wrong one — a compressed length, a temp file's size, a page's stream — and nothing
    /// would notice. Nothing is read out of the span; only <see cref="ReadOnlySpan{T}.Length"/> is.
    /// </param>
    /// <param name="report">The run's accumulator. Its message table must know W7001 — compose <see cref="PdfWarnings.Messages"/> in.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="report"/>'s message table has no template for W7001. A host defect, not a
    /// document one: the table is composed once per run and every FS module registers its own range
    /// (FS-00 §8).
    /// </exception>
    public static void Record(ReadOnlySpan<byte> pdf, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        // "Exceeds", so a document of exactly BudgetBytes says nothing. The whole content of the
        // clause is on one side of this comparison, which is why the tests drive both sides of it a
        // single byte apart rather than at a comfortable distance.
        if (pdf.Length <= BudgetBytes)
        {
            return;
        }

        // No location: the finding is the document's, and W7001's template names neither a sheet
        // nor a cell. The F-REC-stale-detect pairing, for the same reason.
        report.Warn(
            PdfWarnings.OutputSizeBudgetExceeded,
            WarningSeverity.Warn,
            [Megabytes(pdf.Length)],
            location: null);

        // One occurrence at the same decision point. `rendered` is FS-09 §3's "faithful per the FS
        // rule for this feature" and that is what happened: the page a viewer opens is the page the
        // display list asked for, and §12 says outright that the budget is not a deviation from it.
        // The feature this records IS the warning — spec/features.yaml calls it "50 MB output
        // warning" — so the occurrence is the breach, and there is exactly one per document.
        report.Add(
            Features.F_PDF_SizeBudget,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, OutputObjectId));
    }

    /// <summary>
    /// The <c>{sizeMB}</c> operand for a byte count: megabytes at <see cref="MessageDecimals"/>
    /// decimal places, rounded <b>up</b>, invariant culture.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>FS-07 states neither the places nor the direction</b>, and both are visible in the
    /// sentence, so neither could be left as two live readings. They are derived from the template
    /// rather than chosen, and recorded as FS-07 OPEN-12.
    /// </para>
    /// <para>
    /// <b>One place, because the template prints the budget as an integer.</b> W7001 reads "Output
    /// PDF is {sizeMB} MB (budget 50 MB)", so a size written with no decimals would render every
    /// breach below 50.5 MB as "50 MB (budget 50 MB)" — a sentence that denies itself. One place is
    /// the fewest that separates the two numbers, and that is the whole of the argument: it is
    /// OPEN-12's argument and no second one, because a provisional form recorded in two places has to
    /// be derived the same way in both. FS-07 offers no worked value to take a width from — <c>{sizeMB}</c>
    /// occurs in it exactly twice, as the placeholder in the W7001 template row and inside OPEN-12
    /// itself. (<c>Fs07WarningTableTests</c>'s <c>63.4</c> is a test's own operand for exercising
    /// <c>Format</c>, not a width the FS states.)
    /// </para>
    /// <para>
    /// <b>Up, because the sentence is a claim that the budget was exceeded.</b> Rounding to nearest
    /// would print "50.0 MB (budget 50 MB)" for anything up to 52,481,228 bytes — over budget, and
    /// reading as within it. A ceiling can overstate by less than 0.1 MB and can never understate,
    /// which is the direction FS-00 §10 wants of a warning that exists to be believed.
    /// </para>
    /// <para>
    /// <b><see cref="decimal"/>, not <see cref="double"/>.</b> The quotient of an
    /// <see cref="int"/> byte count and <see cref="BytesPerMegabyte"/> is exact in decimal (at most
    /// 24 significant digits for any array length), and a ceiling is precisely the operation that
    /// turns a binary64 value one ulp above a tenth into the next tenth. Invariant culture for
    /// <see cref="PdfOperands"/>'s reason: a warning that reads differently on a German host breaks
    /// goldens and support triage alike.
    /// </para>
    /// </remarks>
    /// <param name="byteLength">The document's length in bytes.</param>
    /// <returns>The operand, e.g. <c>50.1</c>.</returns>
    internal static string Megabytes(int byteLength) =>
        (Math.Ceiling((decimal)byteLength / BytesPerMegabyte * MessageQuantum) / MessageQuantum)
            .ToString(
                "F" + MessageDecimals.ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);

    /// <summary>Ten raised to <paramref name="places"/>, as an exact decimal.</summary>
    /// <param name="places">The exponent.</param>
    /// <returns>The power.</returns>
    private static decimal Power10(int places)
    {
        decimal quantum = 1m;
        for (int place = 0; place < places; place++)
        {
            quantum *= 10m;
        }

        return quantum;
    }
}
