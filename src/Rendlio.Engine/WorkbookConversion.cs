using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Licensing;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Render.Pdf;
using Rendlio.Render.Png;
using Rendlio.Report;
using Rendlio.Text;
using SkiaSharp;

namespace Rendlio.Engine;

/// <summary>
/// The FS-00 §3 pipeline whole, for all three of FS-10 §2's <c>--format</c> values: PARSE → MODEL →
/// the FS-06 text stage → LAYOUT → the FS-07 back-end <c>--format</c> selects → the FS-12 §10 scope.
/// A workbook's bytes go in and a PDF 1.7 document, a PDF/A-2b document — <see cref="Profile"/>
/// selects which, and it is the only thing those two runs differ in — or one PNG per printed page
/// comes out, with the FS-09 §2 facts only a completed run knows filled in.
/// </summary>
/// <remarks>
/// <para>
/// <b>The composition, and only the composition.</b> Every stage below is another module's, called
/// in FS-00 §3's order and given what the previous one produced; nothing here decides how a page is
/// laid out, which glyphs are retained, what a PDF operator looks like or which pixel a glyph's
/// outline covers. FS-00 §4 puts the sequence in this project because it is the only one that
/// references everything, and <see cref="WorkbookInspection"/> is its sibling: the diagnose pipeline
/// stops after MODEL and this one does not.
/// </para>
/// <para>
/// <b>Three formats, two back-ends, one display list.</b> The three counts differ on purpose and
/// the middle one is the structure below: FS-07 §10 rasterises "from the <em>same</em>
/// <c>DocumentIr</c> — never from the PDF", so the two arms are two readings of what LAYOUT
/// produced rather than a pipeline. The same <see cref="DocumentIr"/>, after the same
/// <c>--pages</c> selection, goes either to FS-07 §1's emitter — where <c>pdf</c> and <c>pdfa</c>
/// differ in <see cref="Profile"/>'s answer and in nothing else — or to FS-07 §10's rasteriser,
/// which reaches no profile at all. What the raster arm needs and the display list does not carry
/// is §11's <c>fontId</c> → face lookup, and <see cref="ResolverFaceSource"/> is where that seam
/// meets this conversion's resolver.
/// </para>
/// <para>
/// <b>What is not here — and the format that is not here either.</b> None of FS-10 §2's three
/// <c>--format</c> values is missing any more, so <see cref="UnsupportedOutputFormatException"/> is
/// left as <see cref="Profile"/>'s discard arm alone: the answer for an <see cref="OutputFormat"/>
/// this enum gains before a front carries it. That guard is deliberately <em>not</em> a user-facing
/// refusal, and cannot become one by accident — FS-10 §7.1's echo puts the <c>--format</c> token
/// into <c>canonicalizedOptionsJson</c> before any pipeline runs, so a value with no token stops
/// <see cref="ConversionEngine.Convert"/> at the envelope and never reaches here. A caller has to
/// assemble the pipeline itself to see it, which is the standing FS-14's library path gives it and
/// what <c>WorkbookConversionTests</c> holds at both depths. No recalculation stage: FS-11's
/// <c>strict-v1</c> is M4's and FS-10 §2 refuses the flag before a run begins.
/// </para>
/// <para>
/// <b>Its CLI caller is <c>ConvertCommand</c></b> (RE-992), which resolves FS-10 §2's <c>-o</c> into
/// a <see cref="ConversionDestination"/>, hands over the FS-15 §5 outcome and the two values FS-07
/// §8.6 makes the host's, and maps every <see cref="ConversionRefusedException"/> below onto FS-10
/// §4's exit-3 row. FS-00 §4 is what keeps the two apart: the sequence is here because this is the
/// only project that references every stage, and the CLI passes the pipeline through rather than
/// sequencing it.
/// </para>
/// <para>
/// <b>Determinism (FS-00 §3 R4, FS-07 §8).</b> Two runs of one workbook under one set of options
/// produce byte-identical output — a PDF under either profile, or a PNG set page for page — and
/// nothing in this file reads a clock, a random source or the environment to make that true: the
/// instant and the sixteen entropy bytes a non-deterministic run needs arrive on
/// <see cref="ConversionRequest.Now"/> and <see cref="ConversionRequest.Entropy"/>, and a
/// deterministic run reads neither. Both are resolved before PARSE, so a host that owes one and
/// supplied none is told before a workbook's worth of work is spent finding out.
/// <c>EngineDeterminismSourceTests</c> sweeps this project's sources for the APIs by name.
/// </para>
/// <para>
/// <b>Five things are refused rather than approximated</b>, four with an Open-decisions row and a
/// documented fallback: a <c>--sheets</c> name the workbook has not got (FS-10 §2's own "unknown
/// name → exit 3", <see cref="UnknownSheetException"/>), a <c>--pages</c> selection naming a page
/// the document has not got (FS-10 <b>OPEN-10</b>, <see cref="PageSelectionOutOfRangeException"/>),
/// a workbook whose selection paginates to nothing (FS-10 <b>OPEN-19</b>,
/// <see cref="NoPrintableContentException"/>), a <c>--png-pattern</c> that cannot name this
/// document's pages (FS-07 §10.4 and FS-07 <b>OPEN-9</b>,
/// <see cref="PngNamePatternRefusedException"/>) and a <c>{stem}</c> pattern over an input with no
/// file name (FS-10 <b>OPEN-22</b>, <see cref="PngStemUnavailableException"/>). None invents a
/// warning code, which FS-00 §15 rule 2 forbids; all five leave the report FS-12 §10.4 still emits.
/// </para>
/// </remarks>
public static class WorkbookConversion
{
    /// <summary>
    /// The location the run's own decisions are recorded against when they are about the workbook
    /// rather than about a sheet or a cell: the style part, which is where the Normal font request
    /// FS-06 §1 resolves comes from.
    /// </summary>
    /// <remarks>
    /// FS-09 §2 requires a location to carry at least one non-null component and FS-01 OPEN-12 reads
    /// an <c>objectId</c> as "the part this part-level finding is about". The Normal face is
    /// resolved from <c>xl/styles.xml</c> and the subset pass is over the faces that resolution
    /// produced, so both name it; a per-cell location would be a claim about which cell asked, and
    /// neither of those two decisions has one.
    /// </remarks>
    private const string StylesPart = "xl/styles.xml";

    /// <summary>
    /// The pipeline for a workbook on disk.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <param name="destination">Where the document and any <c>--emit-ir</c> diagnostic belong.</param>
    /// <param name="license">
    /// What FS-15 §5 concluded for this run. Recorded into the report before any stage runs (§12),
    /// and its <see cref="LicenseOutcome.IsWatermarked"/> is FS-03 §12's layer 9.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException">Another argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The path is a parameter of the pipeline rather than of <see cref="ConversionRequest"/>, for
    /// the reason <see cref="WorkbookInspection.ForFile"/> gives: FS-10 §7.1 keeps stream endpoints
    /// out of the options echo, and the request carries no paths at all.
    /// </remarks>
    public static ConversionPipeline ForFile(
        string path,
        ConversionDestination destination,
        LicenseOutcome license)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        // Two handles on one file, never at the same time: the container walk closes before the
        // digest pass opens (see Convert). A single delegate that handed the same stream to both
        // would have to rewind a stream FS-12 §3.1 has already read to the end of.
        return For(
            governor => GuardedPackage.Open(path, governor),
            () => File.OpenRead(path),
            destination,
            license);
    }

    /// <summary>
    /// The pipeline for a container a caller opens itself — FS-10 §2's <c>-</c>, and FS-14's
    /// library path.
    /// </summary>
    /// <param name="open">
    /// Opens the container under the run's governor. Called once, and its result is disposed by the
    /// pipeline before <paramref name="openInput"/> is.
    /// </param>
    /// <param name="openInput">
    /// Opens the input's raw bytes from the beginning, for FS-07 §8.2's document id. Called at most
    /// once, and only for a <c>--deterministic</c> run; the stream is disposed by the pipeline.
    /// </param>
    /// <param name="destination">Where the document and any <c>--emit-ir</c> diagnostic belong.</param>
    /// <param name="license">What FS-15 §5 concluded for this run.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>Why the bytes are read a second time rather than tapped off the first read.</b> FS-07 §8.2
    /// hashes <c>inputBytes ‖ canonicalizedOptionsJson</c> — the container's own bytes, not their
    /// digest, so <see cref="InputInfo.Sha256"/> cannot stand in for them. <see cref="GuardedPackage"/>
    /// exposes no raw container stream and adding one would put a second job on the FS-12 §3.1 walk,
    /// whose whole contract is that it reads a hostile archive exactly once and under a cap. FS-00
    /// §3 R3 confines reading to PARSE, and this read is inside it. The cost is one sequential pass
    /// with a 64-bit hash state and no buffer of the file, paid only by a run that asked for a
    /// reproducible document id.
    /// </para>
    /// </remarks>
    public static ConversionPipeline For(
        Func<ResourceGovernor, GuardedPackage> open,
        Func<Stream> openInput,
        ConversionDestination destination,
        LicenseOutcome license)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(openInput);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(license);

        return (context, outputs) => Convert(context, outputs, open, openInput, destination, license);
    }

    private static ReportEnvelope Convert(
        ConversionContext context,
        PartialOutputScope outputs,
        Func<ResourceGovernor, GuardedPackage> open,
        Func<Stream> openInput,
        ConversionDestination destination,
        LicenseOutcome license)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outputs);

        ResourceGovernor governor = context.Governor;
        ReportBuilder report = context.Report;
        ConversionRequest request = context.Request;
        ConvertOptions options = request.Options;

        // FS-15 §12, first and once — the arrangement ConvertCommand.AcceptInput already has, and
        // for its reasons: the decision was taken before the run began (FS-00 §3 R2), and a run that
        // ends in a terminal condition still emits its report (FS-12 §10.4) and would otherwise lose
        // it. Ahead even of the refusals below, so a run this build declines still says in its
        // report which licence it declined under.
        license.RecordInto(report);

        // FS-07 §7 selects the profile from FS-10 §2's --format, and this pipeline carries all
        // three of the values: `pdf` and `pdfa` map onto §7's two profiles, and `png` maps onto no
        // profile at all — FS-07 §10's rasteriser reaches no PdfProfile, which is what the null
        // stands for and not an absent decision. Resolved here rather than at the emitter call
        // below: it is true of the options whatever the input turns out to be, and Profile's
        // discard arm — the one refusal left, for a value the enum gains before a front does — then
        // fires before PARSE rather than spending a workbook's worth of work to say so.
        PdfProfile? profile = options.Format == OutputFormat.Png ? null : Profile(options.Format);

        // Everything else the host owes this run, checked before a byte is read rather than at the
        // line that first needs it: each is a fact about the request and none can become true
        // during the run, so discovering one missing after LAYOUT would throw a document away to
        // say something that was knowable at the start.
        CultureSpec culture = RenderCulture(options);
        DateOnly referenceDate = RequireResolved(options);

        // FS-07 §8.6: a non-deterministic run differs from a deterministic one ONLY in real UTC
        // timestamps and a random document id, and FS-00 §9 forbids this project to produce either.
        // So both are required of the host rather than defaulted — see ConversionRequest.Now.
        //
        // The instant is asked for whatever the format, because it is the run's rather than the
        // document's: LAYOUT reads it below through CfReferenceDate.Resolve whatever is emitted
        // afterwards. The sixteen entropy bytes are the document's, and only a PDF-family document
        // has an /ID to put them in (§10.3 writes no id and no timestamp chunk into a PNG) — so a
        // raster run is not asked for bytes it has nowhere to carry, and a PDF-family run that
        // cannot be given them is refused HERE rather than at the PdfDocMeta three stages down.
        // That is the block above's rule applied to its own last row: the fact is knowable before a
        // byte is read, and discovering it after LAYOUT would throw a document away to say so.
        DateTimeOffset instant = options.Deterministic
            ? PdfDates.DeterministicInstant
            : request.Now ?? throw HostMustSupply(nameof(ConversionRequest.Now));
        byte[]? entropy = options.Deterministic || options.Format == OutputFormat.Png
            ? null
            : Entropy(request);

        TimeSpan startedAt = governor.Elapsed;

        // ---- FS-00 §3 stages 1-2, and the one other thing R3 lets PARSE do: read. ----
        (LoadedWorkbook loaded, byte[]? contentId) = governor.RunStage(PipelineStage.Parse, () =>
        {
            LoadedWorkbook workbook;
            using (GuardedPackage package = open(governor))
            {
                workbook = WorkbookLoading.Load(package, governor, report);
            }

            // After the container handle is closed, so the two reads of one file never overlap, and
            // only for the run that needs it: FS-07 §8.2's derivation is deterministic mode's, and
            // the id it derives is the PDF's `/ID` — which both profiles carry, so the test is
            // against the raster front and not against `pdf` alone. §10.3 puts no id and no
            // timestamp chunk into a PNG at all, so a raster run has nowhere to carry one and does
            // not pay for a second sequential pass over the largest thing a conversion touches.
            byte[]? id = options.Deterministic && options.Format != OutputFormat.Png
                ? DeterministicDocumentId(openInput, options, request.Limits)
                : null;

            return (workbook, id);
        });

        TimeSpan parsedAt = governor.Elapsed;
        WorkbookModel workbook = loaded.Workbook;

        // FS-10 §2's "unknown name → exit 3", at the first moment there is a workbook for a name to
        // be unknown to and before a single page is laid out. Ahead of LAYOUT rather than after it
        // because a selection naming one real sheet and one mistyped one paginates: checking
        // afterwards would refuse a run whose document had already been written.
        RequireKnownSheets(options, workbook);

        // ---- FS-06 §1/§6: one resolver and one shaper per conversion. ----
        // The host owns both lifetimes (LayoutInputs.Shaper's remarks). The shaper is what FS-06
        // §11.1's glyph union accumulates into, so it is read after LAYOUT and disposed after that.
        var fonts = new FontResolver(
            new FontResolverOptions
            {
                FontDirectories = options.FontsDirs,
                UseSystemFonts = options.UseSystemFonts,

                // FS-12 §16 decides which options are honoured at all, and two of this record's
                // rows are among them — a sandboxed run scans no user directory and admits no OS
                // font. Carried from the options rather than read from SandboxPolicy.Current for
                // the reason ConvertOptions.Sandbox gives: the run is a pure function of what it
                // was handed. FontsCommand composes the same three the same way.
                Sandbox = options.Sandbox ? SandboxPolicy.On : SandboxPolicy.Off,
            },
            report);

        using var shaper = new TextShaper(fonts, report);

        // FS-03 §2.1's "receives the Normal style's resolved face". The request is NormalFont's, so
        // the family and size the columns are measured with are the ones every cell inherits.
        ResolvedFont normalFace = fonts.Resolve(
            NormalFont.KeyOf(loaded.Styles),
            ReportLocation.ForObject(null, StylesPart));

        var inputs = new LayoutInputs(
            loaded.Styles,
            normalFace,
            NormalFont.SizePtOf(loaded.Styles),
            fonts,
            shaper,
            request.Limits,
            // Through CfReferenceDate.Resolve rather than straight from `referenceDate`, even
            // though its first argument is non-null here and therefore wins: §5.7's three-branch
            // precedence has one implementation and reading it a second way here is how the
            // engine's answer and W2503's printed date come to differ. The third argument is what
            // that function reaches for when the host resolved nothing, which RequireResolved has
            // already refused — it is passed, derived from this run's own instant, rather than
            // stubbed.
            CfReferenceDate.Resolve(
                referenceDate,
                options.Deterministic,
                DateOnly.FromDateTime(instant.UtcDateTime)),
            RendlioBuild.Version,
            request.Input.Sha256);

        var renderOptions = new RenderOptions(
            options.Deterministic,
            ReferenceDateTime(referenceDate),
            culture,
            request.Input.FileName ?? string.Empty,
            options.Sheets,
            options.Title,
            license.IsWatermarked);

        // ---- FS-00 §3 stage 5. ----
        LayoutResult layout = governor.RunStage(
            PipelineStage.Layout,
            () => new LayoutEngine(inputs).Layout(workbook, renderOptions, report));

        TimeSpan laidOutAt = governor.Elapsed;

        // FS-01 §4.9, against the selection LAYOUT actually considered rather than a second reading
        // of --sheets: PageMaps carries one entry per sheet the stage walked, so a chartsheet inside
        // the selection is `unsupported` (exit 2) and one outside it is `skipped`. WorkbookInspection
        // passes the whole workbook here because a diagnose excludes nothing; a conversion does.
        UnrenderedSheets.Report(
            workbook.Sheets,
            layout.PageMaps.Select(static map => map.SheetIndex).ToHashSet(),
            report);

        // The document's own page count, taken before --pages narrows it: FS-07 §10.4's {page} and
        // {pages} are the workbook's numbering under this pipeline's documented fallback (FS-07
        // OPEN-20), so the count the names are expanded over is this one and not the selection's.
        int documentPages = layout.Ir.Pages.Count;
        DocumentIr document = SelectPages(layout.Ir, options, out IReadOnlyList<int> selectedPages);

        // ---- FS-00 §3 stage 7, and FS-12 §10's single write site. ----
        // Each arm prepares what only it needs before opening its bracket, and the bracket is taken
        // twice rather than once for that reason: FS-09 §2 has four timing fields for a pipeline
        // with more stages than that, so the subsetting — and the pattern expansion opposite it —
        // belongs to none of the three and is carried only by the total. Claiming either as render
        // time would be a number nothing measured.
        TimeSpan renderStartedAt;
        int pageCount;

        if (options.Format == OutputFormat.Png)
        {
            // FS-07 §10, entire: no emitter, no subset and no document id — the raster path draws
            // each glyph's outline out of the whole face (§11) and §10.3 writes no metadata chunk.
            // The names are resolved first because a pattern this document cannot be named by is
            // FS-10 §4's exit 3 and must leave the directory as it found it (FS-12 §10.3): expanding
            // after the first page had been rasterised would have written a temp file to delete.
            IReadOnlyList<string> names = PageNames(
                options.PngPattern,
                request.Input.FileName,
                documentPages,
                selectedPages);

            var faces = new ResolverFaceSource(fonts);

            renderStartedAt = governor.Elapsed;
            pageCount = governor.RunStage(
                PipelineStage.Render,
                () => WritePages(outputs, destination, document, options.Dpi, faces, names));
        }
        else
        {
            // The profile this arm plays under, resolved before PARSE and non-null for exactly the
            // formats that reach it: `png` is the only value Profile maps to none, and the arm
            // above took it. The `??` arm is unreachable and is a stated guard rather than a `!` —
            // the same choice the document id below makes, and for the same reason: a suppression
            // here would be the one place a document could be emitted under no profile at all.
            PdfProfile pdfProfile = profile
                ?? throw new UnsupportedOutputFormatException(options.Format);

            // ---- FS-06 §11: the subset, over the union the shaper accumulated during LAYOUT. ----
            // FS-06 OPEN-18 puts the union on the shaper and not on LayoutResult, so this is where a
            // host reads it: after the stage has finished, before the shaper is disposed.
            IReadOnlyDictionary<int, PdfFontPayload> payloads = Payloads(fonts, shaper, report);

            var meta = new PdfDocMeta(
                Title(document.Meta.Title, request.Input.FileName),
                $"{EngineInfo.Name} {RendlioBuild.Version}",
                EngineInfo.Name,
                instant,
                instant,
                DocumentId(contentId, entropy));

            renderStartedAt = governor.Elapsed;
            pageCount = governor.RunStage(PipelineStage.Render, () =>
            {
                using var emitter = new PdfSharpEmitter(document);
                byte[] pdf = IrPlayback.Play(document, emitter, meta, pdfProfile, payloads);

                // FS-07 §12, on the bytes EndDoc returned and before they are written: the budget is
                // a report entry and never a refusal, so the same bytes go on to the scope either
                // way.
                PdfSizeBudget.Record(pdf, report);

                // FS-07 §7 row 5's report half, from the tallies the emission kept. FS-07 §1 freezes
                // IPdfEmitter as "IR in, bytes out" and nothing on it reaches a ReportBuilder, so the
                // emitter counts at the moment of decision and the driver of the playback records it —
                // which is this, and until this change was nobody: the counts are non-zero only under
                // PdfA2b, and no pipeline could reach that profile. Read after EndDoc, which
                // IrPlayback.Play has called by the line above, and unconditional on the profile
                // because both counts are zero for a Pdf17 document and Record says nothing about a
                // zero. The pairing with PdfSizeBudget.Record is the one PdfNotdefPlaceholders' own
                // remarks describe.
                PdfNotdefPlaceholders.Record(
                    emitter.NotdefPlaceholders,
                    emitter.NotdefOutlinesUnavailable,
                    report);

                Write(outputs, destination, pdf, document);
                return document.Pages.Count;
            });
        }

        TimeSpan renderedAt = governor.Elapsed;

        foreach (Sheet sheet in workbook.Sheets)
        {
            // Every sheet of the workbook, in workbook order — FS-09 §2's own example lists an
            // unprinted one as `printed: false` rather than omitting it. A sheet LAYOUT never
            // considered has no page map and is therefore not printed, which is the honest answer
            // for a hidden sheet and for one --sheets excluded.
            report.AddSheet(new SheetEntry(sheet.Name, sheet.Index, Printed(layout, sheet.Index)));
        }

        return context.Envelope with
        {
            PageCount = pageCount,
            Formulas = loaded.Formulas,

            // Off the governor's monotonic counter, which is the only elapsed time FS-12 §8.1 has
            // this run measure. Each of the three brackets one RunStage call and nothing else, so
            // they sum to less than the total by exactly the composition between them — the text
            // stage, the subsetting, and the report assembly below.
            Timings = new Timings(
                (parsedAt - startedAt).TotalMilliseconds,
                (laidOutAt - parsedAt).TotalMilliseconds,
                (renderedAt - renderStartedAt).TotalMilliseconds,
                governor.Elapsed.TotalMilliseconds),
        };
    }

    /// <summary>
    /// FS-10 §2's <c>--sheets</c> against the workbook that was read.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="workbook">The workbook PARSE produced.</param>
    /// <exception cref="UnknownSheetException">A named sheet is not in the workbook.</exception>
    /// <remarks>
    /// The first name §2 does not know, and not all of them: FS-10 §4's exit-3 row asks for "exactly
    /// what and the remedy", and a user who mistyped two names fixes them one run at a time either
    /// way. Walked in the order the user typed, so which one is reported is their list's order
    /// rather than the workbook's.
    /// </remarks>
    private static void RequireKnownSheets(ConvertOptions options, WorkbookModel workbook)
    {
        if (options.Sheets is not IReadOnlyList<string> requested)
        {
            return;
        }

        // Every sheet the workbook declares, not only the printable ones — see
        // UnknownSheetException's remarks. `Sheet.Name` is the unescaped name §2 matches against.
        string[] names = [.. workbook.Sheets.Select(static sheet => sheet.Name)];

        foreach (string name in requested)
        {
            if (!names.Contains(name, StringComparer.Ordinal))
            {
                throw new UnknownSheetException(name, names);
            }
        }
    }

    /// <summary>
    /// FS-10 §2's <c>--pages</c>, applied where §2 says it applies: after pagination.
    /// </summary>
    /// <param name="ir">The document LAYOUT produced.</param>
    /// <param name="options">The run's options.</param>
    /// <param name="pageNumbers">
    /// Which pages of <paramref name="ir"/> survived, 1-based and in the order they are returned in
    /// — the whole document for <c>all</c>. FS-07 §10.4's <c>{page}</c> is this number under the
    /// fallback FS-07 <b>OPEN-20</b> records, so the naming arm needs it and cannot recover it from
    /// the narrowed document, whose pages have lost their position.
    /// </param>
    /// <returns><paramref name="ir"/> itself for <c>all</c>, or a copy carrying only the selected pages.</returns>
    /// <exception cref="NoPrintableContentException">The document has no pages at all (FS-10 OPEN-19).</exception>
    /// <exception cref="PageSelectionOutOfRangeException">The selection names a page the document has not got (FS-10 OPEN-10).</exception>
    /// <remarks>
    /// <para>
    /// <b>The zero-page case is answered before the selection is.</b> It is a fact about the
    /// document and not about what was selected within it, so <c>--pages all</c> and <c>--pages 3</c>
    /// on a workbook that paginates to nothing get the same sentence — the one naming the cause. The
    /// other order would tell a user who wrote <c>--pages 3</c> that page 3 is missing from a
    /// document that has no pages at all.
    /// </para>
    /// <para>
    /// <b><c>fonts[]</c> is not narrowed with the pages, deliberately.</b> The ids on every
    /// <c>IrTextOp</c> index that array (FS-08 §3), so dropping an entry would renumber the rest and
    /// silently repoint every remaining run at another face. A selection that drops the only page
    /// using a face therefore embeds a subset nothing draws — larger than it needs to be, and not a
    /// rendering deviation: FS-07 §7 row 4 requires every declared font embedded, and the glyph
    /// union FS-06 §11.1 subsets from is the <em>conversion's</em> (FS-06 OPEN-18), not the
    /// document's.
    /// </para>
    /// </remarks>
    private static DocumentIr SelectPages(
        DocumentIr ir,
        ConvertOptions options,
        out IReadOnlyList<int> pageNumbers)
    {
        if (ir.Pages.Count == 0)
        {
            throw new NoPrintableContentException();
        }

        if (!PageSelection.TryParse(options.Pages, out PageSelection? selection, out string? error))
        {
            // Unreachable from a host that read its own options — FS-10 §2's reader refuses a
            // malformed value with exit 3 before a run begins, and ConvertOptions.Pages documents
            // that it holds a §2 value. Loud rather than silently treated as `all`, which would
            // render a document nobody asked for.
            throw new ArgumentException(
                $"--pages '{options.Pages}' is not an FS-10 §2 selection: {error}",
                nameof(options));
        }

        // `all` is the whole document, and returning it unchanged is not only cheaper than
        // re-indexing: it keeps the reference identity a caller comparing the emitted document
        // against the stage's output would expect. The numbers are still materialised, because the
        // naming arm needs 1…N as values rather than as a special case it would have to know about.
        if (selection.IsAll)
        {
            pageNumbers = [.. Enumerable.Range(1, ir.Pages.Count)];
            return ir;
        }

        if (!selection.TryResolve(ir.Pages.Count, out IReadOnlyList<int> pages, out int missingPage))
        {
            throw new PageSelectionOutOfRangeException(selection.Canonical, missingPage, ir.Pages.Count);
        }

        pageNumbers = pages;
        return ir with { Pages = [.. pages.Select(page => ir.Pages[page - 1])] };
    }

    /// <summary>
    /// FS-06 §11.6's per-font handoff, as the record <c>Rendlio.Render.Pdf</c> can name.
    /// </summary>
    /// <param name="fonts">The conversion's resolver.</param>
    /// <param name="shaper">The conversion's shaper, holding FS-06 §11.1's union.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <returns>One payload per subset, keyed by <c>IrFont.Id</c>.</returns>
    /// <remarks>
    /// The copy is mechanical and preserves order, which <see cref="PdfFontPayload"/>'s remarks
    /// require rather than restore: the gids ascend and both dictionaries enumerate ascending by
    /// gid, so an emitter writing a <c>/W</c> array or a <c>CIDSet</c> straight out of them produces
    /// the same bytes on every host. This is the one place the mapping exists — FS-00 §3 R1 keeps
    /// <c>Rendlio.Text</c> out of an emitter's reference closure, so the orchestrator makes it.
    /// </remarks>
    private static Dictionary<int, PdfFontPayload> Payloads(
        FontResolver fonts,
        TextShaper shaper,
        ReportBuilder report)
    {
        var location = ReportLocation.ForObject(null, StylesPart);
        Dictionary<int, PdfFontPayload> payloads = [];

        foreach (FontSubset subset in new FontSubsetter(fonts, report).SubsetAll(shaper.Usage, location))
        {
            payloads.Add(
                subset.IrFontId,
                new PdfFontPayload(
                    subset.SubsetBytes,
                    subset.SubsetTag,
                    subset.UsedGids,
                    subset.GidToUnicode,
                    subset.GidToAdvance,
                    subset.UnitsPerEm,
                    subset.GlyphCount));
        }

        return payloads;
    }

    /// <summary>
    /// Writes the PDF, and FS-10 §2's <c>--emit-ir</c> beside it, through the one scope
    /// (FS-12 §10).
    /// </summary>
    /// <param name="outputs">The run's scope. Never committed here — that is <see cref="OutputProtocol"/>'s.</param>
    /// <param name="destination">Where each belongs.</param>
    /// <param name="pdf">The bytes <c>EndDoc</c> returned.</param>
    /// <param name="document">The display list those bytes were played from.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is not a single-document destination.</exception>
    /// <exception cref="InvalidOperationException">The document fails an FS-08 §7 check.</exception>
    /// <remarks>
    /// <b>Both through the same scope, so the diagnostic is promoted with the document or not at
    /// all.</b> <see cref="OutputProtocol.WriteIrFile"/> exists for a caller that has only an IR to
    /// write and opens a scope of its own; using it here would let a run leave an <c>--emit-ir</c>
    /// file describing a document the commit then failed to promote.
    /// </remarks>
    private static void Write(
        PartialOutputScope outputs,
        ConversionDestination destination,
        byte[] pdf,
        DocumentIr document)
    {
        if (destination.Path is { } path)
        {
            outputs.Write(path, stream => stream.Write(pdf));
        }
        else if (destination.Stream is { } sink)
        {
            // FS-12 §10.5: buffered whole and emitted from the commit, because a stream that has
            // already received bytes cannot be rolled back.
            outputs.WriteBuffered(sink, stream => stream.Write(pdf));
        }
        else
        {
            // Reached by a host that resolved a directory destination and then asked for a PDF —
            // FS-07 §10's one-file-per-page shape paired with §1's single document. Refused rather
            // than written into a file named after the directory, and refused as an argument fault
            // for RenderCulture's reason: this is a value that never passed the boundary owning it
            // (FS-10 §2's `-o`), not a run this pipeline could otherwise have made.
            throw new ArgumentException(
                $"--format {OutputFormat.Pdf.ToToken()} writes one document and this run's "
                + "destination names a directory. Build it with ConversionDestination.ToFile or "
                + "ConversionDestination.ToStream.",
                nameof(destination));
        }

        WriteIr(outputs, destination, document);
    }

    /// <summary>
    /// Rasterises the selected pages and writes one PNG each into the destination directory —
    /// FS-07 §10 and §10.4, through FS-12 §10's scope.
    /// </summary>
    /// <param name="outputs">The run's scope. Never committed here: <see cref="OutputProtocol"/>'s <c>Run</c> owns the <c>CommitAll</c> that makes the set all-or-nothing (FS-12 §10 item 2).</param>
    /// <param name="destination">Where the set belongs, and where <c>--emit-ir</c> does.</param>
    /// <param name="document">The pages to draw, after <c>--pages</c>.</param>
    /// <param name="dpi">FS-10 §2's <c>--dpi</c>.</param>
    /// <param name="faces">FS-07 §11's <c>fontId</c> → face lookup for this conversion.</param>
    /// <param name="names">One name per page of <paramref name="document"/>, in its order.</param>
    /// <returns>How many files were written.</returns>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is not a directory destination.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is outside FS-07 §10.1's range.</exception>
    /// <remarks>
    /// <para>
    /// <b>Nothing is promoted here and nothing may be.</b> Each page goes to its own
    /// <c>.rendlio-partial</c> file in the destination directory (FS-12 §10.1) and the whole set is
    /// renamed by the commit above this pipeline or by nothing at all — which is FS-12 §10 item 2's
    /// "Multi-page PNG output renames only after all pages succeeded". A page that fails at page
    /// four therefore leaves the directory exactly as it found it, and that is a property of where
    /// the commit sits rather than of a cleanup step here.
    /// </para>
    /// <para>
    /// <b>The surface is disposed per page and never held.</b> FS-07 §10.1 sizes it from the page
    /// and the resolution, so an A3 sheet at 600 dpi is tens of megabytes of native pixels; keeping
    /// the set alive to encode at the end would multiply that by the page count, for no gain — the
    /// encoded bytes are what the scope wants, and <see cref="PngEncoding.Encode"/> hands them over
    /// as managed memory the FS-12 §7 cap already samples.
    /// </para>
    /// <para>
    /// <b>An out-of-range <c>--dpi</c> throws rather than returning a verdict.</b> FS-10 §2's reader
    /// refuses 95 and 601 with exit 3 before a run begins (<c>PngGeometry.ValidateDpi</c>), so a
    /// value that reaches here is a wiring fault and not user input — the standing
    /// <see cref="PngRasteriser"/> gives it, and the same standing <see cref="RenderCulture"/> gives
    /// an unsupported <c>--culture</c> tag.
    /// </para>
    /// <para>
    /// <b>The one SkiaSharp type this project names, and it is named rather than declared.</b>
    /// FS-07 §10.2 hands back a surface and §10.3 takes one, so a caller standing between the two
    /// has to hold it — and holding it is all this does: nothing here draws, and the
    /// <c>using</c> is what keeps a page's native pixels from outliving its encode. The package is
    /// not a <c>PackageReference</c> of this project because it is already a shipped edge of two
    /// projects this one references by name — <c>Rendlio.Render.Png</c>, which declares it for the
    /// rasteriser, and <c>Rendlio.Text</c>, which declares it for FS-15 §9's outlining — and
    /// central transitive pinning fixes the version in this project's own lock file either way.
    /// Declaring it here would say the orchestrator rasterises, which FS-00 §4 is exactly what it
    /// does not do.
    /// </para>
    /// </remarks>
    private static int WritePages(
        PartialOutputScope outputs,
        ConversionDestination destination,
        DocumentIr document,
        int dpi,
        IFontFaceSource faces,
        IReadOnlyList<string> names)
    {
        if (destination.Directory is not { } directory)
        {
            throw new ArgumentException(
                $"--format {OutputFormat.Png.ToToken()} writes one file per printed page and this "
                + "run's destination names a single document. Build it with "
                + "ConversionDestination.ToDirectory.",
                nameof(destination));
        }

        for (int page = 0; page < document.Pages.Count; page++)
        {
            using SKSurface surface = PngRasteriser.RasterisePage(document.Pages[page], dpi, faces);
            byte[] png = PngEncoding.Encode(surface);

            outputs.Write(Path.Combine(directory, names[page]), stream => stream.Write(png));
        }

        WriteIr(outputs, destination, document);
        return document.Pages.Count;
    }

    /// <summary>
    /// Writes FS-10 §2's <c>--emit-ir</c> through the run's own scope, when the run asked for one.
    /// </summary>
    /// <param name="outputs">The run's scope.</param>
    /// <param name="destination">Where the diagnostic belongs, if anywhere.</param>
    /// <param name="document">The display list the run emitted.</param>
    /// <exception cref="InvalidOperationException">The document fails an FS-08 §7 check.</exception>
    /// <remarks>
    /// <b>The IR is validated before it is serialized</b>, which is the order
    /// <see cref="OutputProtocol.WriteIrFile"/> takes and for its reason: FS-08 §7 returns every
    /// finding with a JSON path where the canonical serializer stops at the first. An invalid
    /// document is an engine bug and exit 5 (FS-08 §7), not a warning. One spelling for both
    /// back-ends, because the diagnostic describes the display list rather than what was made of it
    /// — a second copy on the raster arm would be a second answer to "is this document canonical".
    /// </remarks>
    private static void WriteIr(
        PartialOutputScope outputs,
        ConversionDestination destination,
        DocumentIr document)
    {
        if (destination.IrPath is not { } irPath)
        {
            return;
        }

        IrValidationResult validation = IrValidator.Validate(document);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(
                "the layout IR fails FS-08 §7: "
                + string.Join(
                    "; ",
                    validation.Errors.Select(static error => $"{error.Code} at {error}")));
        }

        byte[] canonical = IrJson.WriteUtf8(document);
        outputs.Write(irPath, stream => stream.Write(canonical));
    }

    /// <summary>
    /// FS-07 §10.4's names for the pages this run writes, expanded from FS-10 §2's
    /// <c>--png-pattern</c>.
    /// </summary>
    /// <param name="pattern">The <c>--png-pattern</c> value, or its FS-10 §2 default.</param>
    /// <param name="fileName">
    /// The FS-09 §2 <c>input.fileName</c>, or <see langword="null"/> for a run whose input was a
    /// stream.
    /// </param>
    /// <param name="documentPages">How many pages LAYOUT paginated, before <c>--pages</c>.</param>
    /// <param name="selectedPages">Which of them this run writes, 1-based and in write order.</param>
    /// <returns>One name per selected page, in that order.</returns>
    /// <exception cref="PngNamePatternRefusedException">The pattern is one FS-07 §10.4 refuses.</exception>
    /// <exception cref="PngStemUnavailableException">It uses <c>{stem}</c> and the input has no file name (FS-10 OPEN-22).</exception>
    /// <remarks>
    /// <para>
    /// <b>Expanded over the whole document and then indexed, which is <b>FS-07 OPEN-20</b>'s
    /// documented fallback.</b> §10.4 makes <c>{page}</c> "the 1-based page number" and
    /// <c>{pages}</c> "the total page count" and does not say whether either is the document's or
    /// the selection's. The fallback in force is the document's: a file's name says which page of
    /// the workbook it is, and does not change when the selection does, so <c>--pages 4</c> writes
    /// <c>book-4.png</c> and not <c>book-1.png</c>. The report's <c>pages.count</c> is the other
    /// number — how many files were written — and the row records that the two differ, the same cost
    /// FS-10 OPEN-10's cell already records for <c>sheets[].printed</c>.
    /// </para>
    /// <para>
    /// <b>The <c>{stem}</c> check comes second, deliberately.</b>
    /// <see cref="PngNamePattern.TryExpand"/> refuses an unknown token and a missing
    /// <c>{page}</c> — §10.4's own rule and FS-07 OPEN-9's fallback — and those are the earlier
    /// faults: a pattern that is not one this rule accepts is not a pattern whose <c>{stem}</c> is
    /// worth discussing. Only a pattern the expansion accepted is then read for the token, and on
    /// one of those a plain <see cref="string.Contains(string, StringComparison)"/> is exact —
    /// every <c>{</c> in an accepted pattern opens one of the three tokens, and none of the three
    /// carries a <c>{</c> after its first character, so the substring occurs exactly where the
    /// expansion saw a stem.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<string> PageNames(
        string pattern,
        string? fileName,
        int documentPages,
        IReadOnlyList<int> selectedPages)
    {
        string stem = fileName is null ? string.Empty : Path.GetFileNameWithoutExtension(fileName);

        if (!PngNamePattern.TryExpand(
            pattern,
            stem,
            documentPages,
            out IReadOnlyList<string>? names,
            out PngNamePatternError? error))
        {
            throw new PngNamePatternRefusedException(pattern, error);
        }

        if (fileName is null && pattern.Contains(PngNamePattern.StemToken, StringComparison.Ordinal))
        {
            throw new PngStemUnavailableException(pattern);
        }

        return [.. selectedPages.Select(page => names[page - 1])];
    }

    /// <summary>The 16 bytes FS-07 §8 makes a document's id.</summary>
    /// <param name="contentDigest">
    /// §8.2's <c>SHA-256(inputBytes ‖ canonicalizedOptionsJson)</c> prefix for a
    /// <c>--deterministic</c> run, or <see langword="null"/> for any other.
    /// </param>
    /// <param name="hostEntropy">
    /// §8.6's sixteen host bytes for a run that is not deterministic, or <see langword="null"/> for
    /// one that is — and for a raster run, which has no <c>/ID</c> to carry either.
    /// </param>
    /// <returns>Exactly <see cref="PdfDocMeta.DocumentIdLength"/> bytes.</returns>
    /// <exception cref="InvalidOperationException">Neither rule produced an id.</exception>
    /// <remarks>
    /// <para>
    /// <b>Exactly one of the two is non-null on this arm, and the same flag decided which</b> —
    /// <c>--deterministic</c>, read once, before PARSE, in the two lines that resolve them. So the
    /// third arm cannot be entered from here, and it is written as a stated guard rather than as a
    /// <c>!</c> for the reason the profile bind three screens up gives: the alternative to saying
    /// so is the one place a document could acquire an id from neither rule and be emitted anyway.
    /// </para>
    /// <para>
    /// <b>Both arrive as values rather than as the request.</b> Taking <c>ConversionRequest</c> and
    /// reading <see cref="Entropy"/> here instead would move the host's missing-entropy refusal
    /// past PARSE, LAYOUT and the subsetting — three stages of work spent to say something that was
    /// knowable before the first byte was read, which is exactly what the block resolving them
    /// forbids.
    /// </para>
    /// </remarks>
    private static byte[] DocumentId(byte[]? contentDigest, byte[]? hostEntropy) =>
        contentDigest ?? hostEntropy ?? throw new InvalidOperationException(
            "neither FS-07 §8.2's digest nor the host's entropy reached the document metadata, so "
            + "this run has no document id and no rule says what it should be.");

    /// <summary>The FS-02 §15.4 snapshot FS-03 §11.2 formats a header's date through.</summary>
    /// <param name="options">The run's effective options.</param>
    /// <returns>The culture <c>--culture</c> named.</returns>
    /// <exception cref="ArgumentException">The tag is not one FS-02 §15.4 carries.</exception>
    /// <remarks>
    /// The refusal is <b>FS-02 OPEN-26</b>'s and is reached only by a host that skipped its own
    /// check — FS-10 §2's reader refuses an unsupported tag with exit 3 before a run begins.
    /// Deliberately not a <see cref="ConversionRefusedException"/>: those are refusals of a run this
    /// pipeline could otherwise have made, and this is a value that never passed the boundary owning
    /// it, which is the same standing <see cref="ConversionEngine.Convert"/> already gives an
    /// undeclared format or recalculation mode.
    /// </remarks>
    private static CultureSpec RenderCulture(ConvertOptions options) =>
        EngineCultures.TryGet(options.Culture, out CultureSpec? culture)
            ? culture
            : throw new ArgumentException(
                $"'{options.Culture}' is not an engine culture. FS-02 §15.4's snapshot carries "
                + string.Join(", ", EngineCultures.SupportedTags)
                + ", matched exactly and case-sensitively.",
                nameof(options));

    /// <summary>FS-07 §9's Title, its three ordered rules.</summary>
    /// <param name="irTitle">
    /// <c>IrMeta.Title</c> — FS-10 §2's <c>--title</c> carried verbatim (FS-08 §3), or
    /// <see langword="null"/> for the run that asked for none.
    /// </param>
    /// <param name="fileName">The input's file name, or <see langword="null"/> for stdin.</param>
    /// <returns>The Title to write, or <see langword="null"/> to omit the field entirely.</returns>
    /// <remarks>
    /// The two nulls mean different things, which is why the resolution happens here and not in the
    /// emitter (<see cref="PdfDocMeta.Title"/>'s remarks): <c>IrMeta.Title</c>'s means "derive from
    /// the filename", <see cref="PdfDocMeta.Title"/>'s means "omit". Rule 3's null is a stdin run
    /// that asked for nothing, and it is <b>FS-07 OPEN-4</b>'s documented fallback — a piped run that
    /// <em>was</em> given a Title takes rule 1 like any other.
    /// </remarks>
    private static string? Title(string? irTitle, string? fileName) =>
        irTitle ?? (fileName is null ? null : Path.GetFileNameWithoutExtension(fileName));

    /// <summary>
    /// FS-03 §11.2's <c>&amp;D</c>/<c>&amp;T</c> source: the run's reference date, at midnight UTC.
    /// </summary>
    /// <param name="referenceDate">The date the host resolved for <c>--reference-date</c>.</param>
    /// <returns>The value <see cref="RenderOptions.ReferenceDateTime"/> takes.</returns>
    /// <remarks>
    /// <para>
    /// <b>Midnight UTC is <b>FS-10 OPEN-20</b>'s documented fallback rather than a reading taken
    /// here.</b> FS-10 §2's row gives the option an <em>ISO date</em>, which carries no time of day;
    /// FS-03 §11.2 gives <c>&amp;T</c> as "current time" and its OPEN-35 records that §11.2 states no
    /// <em>pattern</em> for the time a non-deterministic run injects through this flag — neither
    /// states its <em>value</em>. Midnight is the one instant a date denotes without inventing
    /// information, and it is what a deterministic run's pinned <c>00:00:00</c> already prints, so
    /// the two modes agree. The cost the row records: a non-deterministic run prints
    /// <c>00:00:00</c> for <c>&amp;T</c> rather than the wall clock the field's own words suggest.
    /// </para>
    /// <para>
    /// <b>There is no second arm, because there is no run without a reference date.</b> FS-10 §7.1
    /// resolves the option in the host before the engine is called and calls a null in a completed
    /// conversion's report a defect, and <see cref="RequireResolved"/> refuses one at the top of the
    /// pipeline — so this took a <c>DateOnly?</c> and a fallback instant until RE-989's review found
    /// the fallback unreachable. A branch nothing can enter is a branch whose comment goes on
    /// describing behaviour that does not ship, which is what happened: it read as "with no
    /// reference date stated, <c>&amp;D</c> is today and <c>&amp;T</c> is now", and no run does that.
    /// </para>
    /// <para>
    /// A <c>--deterministic</c> run reads none of this in any case:
    /// <c>HeaderFooterFields.Source</c> takes §11.2's pinned pair whenever
    /// <see cref="RenderOptions.Deterministic"/> is set.
    /// </para>
    /// </remarks>
    private static DateTime ReferenceDateTime(DateOnly referenceDate) =>
        referenceDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>FS-07 §8.2's document id: the first 16 bytes of <c>SHA-256(inputBytes ‖ canonicalizedOptionsJson)</c>.</summary>
    /// <param name="openInput">Opens the input's bytes from the beginning.</param>
    /// <param name="options">The run's effective options.</param>
    /// <param name="limits">The run's FS-12 §5 registry — <c>--timeout</c> and <c>--max-memory</c> are echoed from it.</param>
    /// <returns>Exactly <see cref="PdfDocMeta.DocumentIdLength"/> bytes.</returns>
    /// <remarks>
    /// Incremental and streamed: the input is the largest thing a run touches and hashing it does
    /// not need it in memory. The options half is <see cref="CanonicalOptions.ToUtf8(ConvertOptions,
    /// ResourceLimits)"/> and there is deliberately no second spelling of it — FS-10 §7.1 is the
    /// definition, this file is one of its two consumers, and a second serializer would give one run
    /// two document ids.
    /// </remarks>
    private static byte[] DeterministicDocumentId(
        Func<Stream> openInput,
        ConvertOptions options,
        ResourceLimits limits)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        using (Stream input = openInput())
        {
            byte[] buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }
        }

        hash.AppendData(CanonicalOptions.ToUtf8(options, limits));
        return [.. hash.GetHashAndReset().Take(PdfDocMeta.DocumentIdLength)];
    }

    /// <summary>The 16 bytes a non-deterministic run's document id is (FS-07 §8.6).</summary>
    /// <param name="request">The run's request.</param>
    /// <returns>Exactly <see cref="PdfDocMeta.DocumentIdLength"/> bytes.</returns>
    /// <exception cref="InvalidOperationException">The host supplied none, or supplied the wrong number.</exception>
    private static byte[] Entropy(ConversionRequest request)
    {
        if (request.Entropy is not { } entropy)
        {
            throw HostMustSupply(nameof(ConversionRequest.Entropy));
        }

        if (entropy.Length != PdfDocMeta.DocumentIdLength)
        {
            throw new InvalidOperationException(
                $"FS-07 §8 item 2 makes the document id exactly {PdfDocMeta.DocumentIdLength} bytes, "
                + $"and {nameof(ConversionRequest)}.{nameof(ConversionRequest.Entropy)} carries "
                + $"{entropy.Length}. Truncating or padding it here would make a run's id a function "
                + "of how much entropy the host happened to send.");
        }

        return entropy.ToArray();
    }

    /// <summary>Whether a sheet contributed at least one page (FS-09 §2's <c>sheets[].printed</c>).</summary>
    /// <param name="layout">What LAYOUT produced.</param>
    /// <param name="sheetIndex">The sheet's index in the workbook.</param>
    /// <returns>Whether the page map says it printed.</returns>
    /// <remarks>
    /// Keyed on <c>SheetPageMap.SheetIndex</c> and never on this entry's position: FS-03 §13 makes
    /// the maps the selection's order and the index the workbook's, and the two coincide only while
    /// nothing is excluded.
    /// </remarks>
    private static bool Printed(LayoutResult layout, int sheetIndex) =>
        layout.PageMaps.Any(map => map.SheetIndex == sheetIndex && map.Printed);

    /// <summary>FS-07 §7's profile for one FS-10 §2 <c>--format</c>.</summary>
    /// <param name="format">The run's requested format.</param>
    /// <returns>The profile the FS-07 §1 emitter is played under.</returns>
    /// <exception cref="UnsupportedOutputFormatException">
    /// <paramref name="format"/> reaches no <see cref="PdfProfile"/> at all.
    /// </exception>
    /// <remarks>
    /// <para>
    /// FS-07 §7's opening sentence is the whole of this map — <c>pdf</c> → <see cref="PdfProfile.Pdf17"/>,
    /// <c>pdfa</c> → <see cref="PdfProfile.PdfA2b"/> — and it is a map rather than a default with an
    /// exception so that a fourth <see cref="OutputFormat"/> cannot arrive and be emitted as PDF 1.7
    /// under its own name. That is the failure the refusal exists to prevent, and a
    /// <c>switch</c> whose discard arm refuses is what keeps it a compile-time-visible list.
    /// </para>
    /// <para>
    /// <c>png</c> never arrives here. FS-07 §10's rasteriser is its own child and reaches no
    /// <see cref="PdfProfile"/> at all, so <c>Convert</c> selects the raster arm ahead of this map
    /// rather than asking it for a profile that does not exist. What the discard arm is left
    /// guarding is the case with no front of any kind — an <see cref="OutputFormat"/> the enum
    /// gains before a back-end carries it, which would otherwise be emitted as PDF 1.7 under its
    /// own name.
    /// </para>
    /// </remarks>
    private static PdfProfile Profile(OutputFormat format) => format switch
    {
        OutputFormat.Pdf => PdfProfile.Pdf17,
        OutputFormat.PdfA => PdfProfile.PdfA2b,
        _ => throw new UnsupportedOutputFormatException(format),
    };

    /// <summary>FS-10 §7.1's two "a null here is a defect" rows.</summary>
    /// <param name="options">The run's effective options.</param>
    /// <returns>
    /// The resolved <c>--reference-date</c>, so that what proved it non-null is what hands it on —
    /// a caller re-reading <see cref="ConvertOptions.ReferenceDate"/> afterwards would be holding a
    /// <c>DateOnly?</c> the compiler still asks it to branch on, and a branch nothing can enter is
    /// what <see cref="ReferenceDateTime"/>'s remarks describe going wrong.
    /// </returns>
    /// <exception cref="InvalidOperationException">Either row is unresolved.</exception>
    /// <remarks>
    /// The reference date is the host's to resolve before the engine is called, because FS-00 §9
    /// keeps the clock out of this project, and §7.1 says outright that a completed conversion's
    /// report may not carry a null in it. Refused rather than reported: a report that described its
    /// own options wrongly is worth less than no report, and the host that skipped the resolution
    /// is who has to hear about it (FS-00 §10, exit 5). The value cannot become non-null during a
    /// run, so the check is at the start, where it costs nothing.
    /// </remarks>
    private static DateOnly RequireResolved(ConvertOptions options)
    {
        if (options.ReferenceDate is not DateOnly referenceDate)
        {
            throw HostMustSupply($"{nameof(ConvertOptions)}.{nameof(ConvertOptions.ReferenceDate)}");
        }

        if (options.LicenseMode is null)
        {
            throw HostMustSupply($"{nameof(ConvertOptions)}.{nameof(ConvertOptions.LicenseMode)}");
        }

        return referenceDate;
    }

    /// <summary>The refusal for a value only the host can resolve and did not.</summary>
    /// <param name="member">The member that is unset.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException HostMustSupply(string member) =>
        new($"This conversion needs '{member}', which only the host can resolve: FS-00 §3 R4 and "
            + "§9 keep the clock, the environment and every random source out of src/Rendlio.*, so "
            + "a value derived from one of them arrives on the request or not at all. Supplying a "
            + "stand-in here would put a fact into the document, or the report, that no run "
            + "established.");
}
