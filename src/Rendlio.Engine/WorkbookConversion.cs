using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Charts;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Render.Pdf;
using Rendlio.Render.Png;
using Rendlio.Report;
using Rendlio.Text;
using SkiaSharp;
using IRecalcEngine = Rendlio.Recalc.IRecalcEngine;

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
/// references everything, and <see cref="WorkbookInspection"/> is this same run with its document
/// dropped.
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
/// what <c>WorkbookConversionTests</c> holds at both depths.
/// </para>
/// <para>
/// <b>The formulas</b> are calculated while the workbook is loaded, where that is wanted
/// (<see cref="WorkbookCalculationRequest"/>, FS-11 §3): from there on a result is a result, whoever made it.
/// </para>
/// <para>
/// <b>Its CLI caller is <c>ConvertCommand</c></b> (RE-992), which resolves FS-10 §2's <c>-o</c> into
/// a <see cref="ConversionDestination"/>, hands over the two values FS-07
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
    /// The extension FS-10 §2 gives a <c>--split-sheets</c> document under <c>pdf</c> and
    /// <c>pdfa</c>. A PDF/A-2b file is a PDF file, so there is one extension and not two.
    /// </summary>
    private const string PdfExtension = ".pdf";

    /// <summary>
    /// How a split document's sheet index is written: at least two digits, so a directory sorts
    /// the way the workbook does and a hundredth sheet takes a third digit rather than losing one.
    /// </summary>
    private const string SplitIndexFormat = "D2";

    /// <summary>
    /// The characters a <c>--split-sheets</c> file name may not carry, replaced by <c>_</c>
    /// (FS-10 §2). Spelled out rather than taken from <see cref="Path.GetInvalidFileNameChars"/>,
    /// which differs between Windows and Unix — a name this run produces may not depend on the host
    /// it ran on (FS-00 §3 R4).
    /// </summary>
    private const string ReservedNameChars = "\\/:*?\"<>|";

    /// <summary>
    /// The pipeline for a workbook on disk.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <param name="destination">Where the document and any <c>--emit-ir</c> diagnostic belong.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException">Another argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The path is a parameter of the pipeline rather than of <see cref="ConversionRequest"/>, for
    /// the reason <see cref="WorkbookInspection.ForFile(string)"/> gives: FS-10 §7.1 keeps stream endpoints
    /// out of the options echo, and the request carries no paths at all.
    /// </remarks>
    public static ConversionPipeline ForFile(
        string path,
        ConversionDestination destination) =>
        ForFile(path, destination, engineFactory: null);

    /// <summary>
    /// <see cref="ForFile(string, ConversionDestination)"/> with FS-11 §2.7's engine
    /// source named, so a suite inside <c>rendlio.sln</c> can state which of §2.7 (g)'s worlds it is
    /// asserting about.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <param name="destination">Where the document and any <c>--emit-ir</c> diagnostic belong.</param>
    /// <param name="engineFactory">
    /// FS-11 §4's engine. <see langword="null"/> is the shipped composition — the native adapter,
    /// probed for under §5.3's layout — and is what the public overload passes.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <remarks>
    /// <b>Why this seam exists, and it is not "so a test can inject a fake".</b>
    /// <c>src/Rendlio.Recalc/Rendlio.Recalc.csproj</c> copies <c>artifacts/native/</c> into the
    /// output of every project that references it, test assemblies included, and that directory is
    /// git-ignored: it is absent on a fresh checkout and present in CI, which downloads the
    /// <c>native-shim</c> job's libraries before it builds. A test that let the default composition
    /// decide would therefore assert a different thing on each, and
    /// <c>dotnet test rendlio.sln</c> would return a verdict that depends on whether a container
    /// build had run — which is the very coupling that keeps <c>native/native.sln</c> outside this
    /// solution (CONTRIBUTING.md, "Build &amp; test"). So a suite that asserts (g) case 1 says so here,
    /// and a suite that asserts the shipped probe asserts something true in both worlds.
    /// </remarks>
    internal static ConversionPipeline ForFile(
        string path,
        ConversionDestination destination,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        // Two handles on one file, never at the same time: the container walk closes before the
        // digest pass opens (see Convert). A single delegate that handed the same stream to both
        // would have to rewind a stream FS-12 §3.1 has already read to the end of.
        return For(
            governor => GuardedPackage.Open(path, governor),
            () => File.OpenRead(path),
            destination,
            engineFactory);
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
        ConversionDestination destination) =>
        For(open, openInput, destination, engineFactory: null);

    /// <summary>
    /// <see cref="For(Func{ResourceGovernor, GuardedPackage}, Func{Stream}, ConversionDestination)"/>
    /// with FS-11 §2.7's engine source named — see
    /// <see cref="ForFile(string, ConversionDestination, Func{IRecalcEngine})"/> for
    /// why a suite has to be able to name it.
    /// </summary>
    /// <param name="open">Opens the container under the run's governor.</param>
    /// <param name="openInput">Opens the input's raw bytes from the beginning. Not called for a run that writes nothing.</param>
    /// <param name="destination">Where the document and any <c>--emit-ir</c> diagnostic belong.</param>
    /// <param name="engineFactory">
    /// FS-11 §4's engine. <see langword="null"/> is the shipped composition.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentNullException">Any argument but the last is <see langword="null"/>.</exception>
    internal static ConversionPipeline For(
        Func<ResourceGovernor, GuardedPackage> open,
        Func<Stream> openInput,
        ConversionDestination destination,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(openInput);
        ArgumentNullException.ThrowIfNull(destination);

        return (context, outputs) =>
            Convert(context, outputs, open, openInput, destination, engineFactory);
    }

    private static ReportEnvelope Convert(
        ConversionContext context,
        PartialOutputScope outputs,
        Func<ResourceGovernor, GuardedPackage> open,
        Func<Stream> openInput,
        ConversionDestination destination,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outputs);

        ResourceGovernor governor = context.Governor;
        ReportBuilder report = context.Report;
        ConversionRequest request = context.Request;

        // A run that writes nothing makes one PDF document, whatever set of files the options would name.
        ConvertOptions options = destination.IsNowhere
            ? request.Options with
            {
                Format = request.Options.Format == OutputFormat.Png ? OutputFormat.Pdf : request.Options.Format,
                SplitSheets = false,
            }
            : request.Options;

        // FS-07 §7 selects the profile from FS-10 §2's --format, and this pipeline carries all
        // three of the values: `pdf` and `pdfa` map onto §7's two profiles, and `png` maps onto no
        // profile at all — FS-07 §10's rasteriser reaches no PdfProfile, which is what the null
        // stands for and not an absent decision. Resolved here rather than at the emitter call
        // below: it is true of the options whatever the input turns out to be, and Profile's
        // discard arm — the one refusal left, for a value the enum gains before a front does — then
        // fires before PARSE rather than spending a workbook's worth of work to say so.
        PdfProfile? profile = options.Format == OutputFormat.Png ? null : Profile(options.Format);

        // FS-10 §2's three --split-sheets refusals, in the same place and for the same reason as the
        // block below: each is a fact about the request that no workbook can change, so discovering
        // one after LAYOUT would spend a pagination to say something knowable now. The CLI refuses
        // all three from argv; this arm is the FS-14 library path's and a host's that skipped them.
        if (options.SplitSheets)
        {
            RequireSplittableRun(options, request, destination);
        }

        // Everything else the host owes this run, checked before a byte is read rather than at the
        // line that first needs it: each is a fact about the request and none can become true
        // during the run, so discovering one missing after LAYOUT would throw a document away to
        // say something that was knowable at the start.
        CultureSpec culture = RenderCulture(options);
        DateOnly referenceDate = RequireResolved(options);

        // FS-02 §16.4. Composed once, here, for the same reason the culture is resolved here: it is
        // a fact about the request that cannot become true during the run, and both the style
        // read's report and the layout's render have to be asked of the same value or they will
        // disagree about what a machine-composed id resolved to. An untranslatable pattern throws,
        // and the host has already composed the profile once to refuse that before the run starts
        // (FS-10 §2), so reaching this line with one is a host defect rather than a bad workbook.
        RegionalComposition? regional = options.RegionalProfile is null
            ? null
            : BuiltInFormatCodes.Compose(options.RegionalProfile);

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
        //
        // A run that writes nothing owes neither: its document is dropped, so a fixed instant and an id of
        // zeroes go into it, and the input is not read a second time.
        DateTimeOffset instant = options.Deterministic || destination.IsNowhere
            ? PdfDates.DeterministicInstant
            : request.Now ?? throw HostMustSupply(nameof(ConversionRequest.Now));
        byte[]? entropy = destination.IsNowhere
            ? new byte[PdfDocMeta.DocumentIdLength]
            : options.Deterministic || options.Format == OutputFormat.Png
                ? null
                : Entropy(request);

        TimeSpan startedAt = governor.Elapsed;

        // FS-04 §5.7's date, for the rules and for TODAY() and NOW() in cells: one date for one run.
        DateOnly cfReferenceDate = CfReferenceDate.Resolve(
            referenceDate,
            options.Deterministic,
            DateOnly.FromDateTime(instant.UtcDateTime));

        // ---- FS-00 §3 stages 1-2, and the one other thing R3 lets PARSE do: read. ----
        (LoadedWorkbook loaded, byte[]? contentId) = governor.RunStage(PipelineStage.Parse, () =>
        {
            // strict-v1 refuses to write a document (FS-11 §3.3), and a run that writes none has nothing to refuse.
            RecalcMode mode = destination.IsNowhere && options.EffectiveRecalculate == RecalcMode.StrictV1
                ? RecalcMode.Auto
                : options.EffectiveRecalculate;
            LoadedWorkbook workbook;
            using (GuardedPackage package = open(governor))
            {
                workbook = WorkbookLoading.Load(
                    package,
                    governor,
                    report,
                    regional,
                    calculation: new WorkbookCalculationRequest(mode, cfReferenceDate, engineFactory, culture));
            }

            // After the container handle is closed, so the two reads of one file never overlap, and
            // only for the run that needs it: FS-07 §8.2's derivation is deterministic mode's, and
            // the id it derives is the PDF's `/ID` — which both profiles carry, so the test is
            // against the raster front and not against `pdf` alone. §10.3 puts no id and no
            // timestamp chunk into a PNG at all, so a raster run has nowhere to carry one and does
            // not pay for a second sequential pass over the largest thing a conversion touches.
            byte[]? id = options.Deterministic && options.Format != OutputFormat.Png && !destination.IsNowhere
                ? DeterministicDocumentId(openInput, options, request.Limits)
                : null;

            return (workbook, id);
        });

        TimeSpan parsedAt = governor.Elapsed;
        WorkbookModel workbook = loaded.Workbook;

        // FS-05 §12: which charts are drawn is settled only after LAYOUT. A run that ends before that
        // still names them.
        using var unfinished = new UnfinishedCharts(loaded.ChartDetections, report);

        // FS-10 §2's "unknown name → exit 3", at the first moment there is a workbook for a name to
        // be unknown to and before a single page is laid out. Ahead of LAYOUT rather than after it
        // because a selection naming one real sheet and one mistyped one paginates: checking
        // afterwards would refuse a run whose document had already been written.
        RequireKnownSheets(options, workbook);

        // The two selection rows that are stated against the workbook rather than as values, taken
        // at the same moment and for the same reason: a --range qualifier and an @activeTab index
        // are both "names a sheet this workbook has" questions, and there is now a workbook to ask.
        // Both refuse with FS-10 §4's exit 3 and neither is silently narrowed.
        IReadOnlyList<NameArea> printRanges = PrintRanges(options, workbook);
        int? activeSheetIndex = ActiveSheetIndex(options, workbook);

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

        using var shaper = new TextShaper(fonts, report)
        {
            // FS-12 §6 item 2: a text can take longer than a sheet or a page, at which the layout looks at the clock itself.
            Checkpoint = () => governor.Checkpoint(PipelineStage.Layout),
        };

        // FS-03 §2.1's "receives the Normal style's resolved face". The request is NormalFont's, so
        // the family and size the columns are measured with are the ones every cell inherits.
        ResolvedFont normalFace = fonts.Resolve(
            NormalFont.KeyOf(loaded.Styles),
            ReportLocation.ForObject(null, StylesPart));

        // ---- FS-11 §2.7: one formatting evaluation per conversion. ----
        // Composed after the model is built — stage 3's position, beside CachedValues.ReportOffMode
        // in WorkbookLoading — and disposed after LAYOUT, which is the last stage that asks it
        // anything. FS-04 §5.11's conditions, §5.1's computed operands and §4's formula thresholds
        // are all evaluated through it, per rule and then per cell, against the values the cells have
        // by now: the ones the file carries, or new ones where its formulas were calculated.
        //
        // The engine source is the default one — RecalcCfExpressionEvaluator composes FS-11 §4's
        // native adapter and probes §5.3's runtimes/<rid>/native/ for a library. §2.7's opening
        // sentence is what makes that unconditional here: the scope "runs in the default mode, with
        // no flag, whenever the native engine is available", so this pipeline states no option and
        // reads none. A build with no library reports §2.7 (g) case 1 per rule and finishes, which
        // is the property that makes the library optional rather than required (§5.3).
        //
        // The reference date is CfReferenceDate.Resolve's, the same value the layout stage is given
        // below: FS-11 §2.7 (d) binds TODAY() and NOW() to it, and reading §5.7's precedence a second
        // way here is how the engine's answer and W2503's printed date would come to differ.
        using var expressions = RecalcCfExpressionEvaluator.Create(
            workbook,
            cfReferenceDate,
            governor,
            engineFactory);

        // FS-05 §1's seam, with FS-06's own resolver and shaper rather than a second pair: a chart's
        // IrTextOp.FontId has to index the same DocumentIr.Fonts table the sheet's cells do, and
        // FS-06 §11.1's subset union is accumulated on the shaper this host disposes below.
        var chartPainter = new ChartFramePainter(
            loaded.Charts,
            new ChartRenderContext(
                fonts,
                shaper,
                loaded.Theme,
                new NumberFormatEngine(regional),
                culture,
                workbook.DateSystem.Is1904(),
                loaded.Styles.Palette.LegacyValues,
                report)
            {
                StrictDates = workbook.DateSystem.IsStrict(),
            },
            loaded.ChartDetections);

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
            // stubbed. Resolved once above, because the formatting evaluation is given the same
            // value: one date per module is FS-04 §5.7's own rule.
            cfReferenceDate,
            RendlioBuild.Version,
            request.Input.Sha256,
            regional,

            // FS-03 §12's layer 7 seam, composed here because FS-00 §4 puts Rendlio.Layout and
            // Rendlio.Charts at the same stage and this is the only project that references both
            // (RE-1244). A chart part with no clustered bar plot still comes back unplanned, and
            // FS-05 §12's sentence is what the report then carries for it — see the ledger below.
            ChartPainter: chartPainter,

            // FS-04 §5.11's seam, composed above. Never null from this host: an evaluator whose
            // probe found no library is FS-11 §2.7 (g) case 1 and refuses per rule with the cause
            // named, which is what a conversion on a build carrying no shim has to report — and is
            // a different thing from a host that composed no evaluator at all.
            expressions,

            // FS-01 §2.1.1's two inputs (RE-1254): the theme an SVG picture's MsftOfcThm_* hooks
            // resolve against — the one the style table and the charts above were resolved against
            // — and this run's governor, which the translator reads each SVG part under (FS-12 §4).
            // The layout stage runs inside the governor's LAYOUT bracket below, so a GuardedXml
            // refusal of an SVG part is metered and reported like any other stage's.
            Theme: loaded.Theme,
            Governor: governor);

        var renderOptions = new RenderOptions(
            options.Deterministic,
            ReferenceDateTime(referenceDate),
            culture,
            request.Input.FileName ?? string.Empty,
            options.Sheets,
            DocumentTitle.Of(options.Title, fileName: null, report),
            activeSheetIndex,
            printRanges,
            options.DefaultPaper)
        {
            Links = options.Format != OutputFormat.Png,
        };

        // ---- FS-00 §3 stage 5. ----
        LayoutResult layout = governor.RunStage(
            PipelineStage.Layout,
            () => new LayoutEngine(inputs).Layout(workbook, renderOptions, report));

        TimeSpan laidOutAt = governor.Elapsed;

        // FS-05 §12, now that LAYOUT has said which charts a painter planned: a part no plan
        // consumed keeps the section's sentence — one whose anchor states no rectangle, one no graphic
        // frame embeds, and one whose family is not drawn. A part that WAS planned is silent here and
        // carries the renderer's own occurrences instead, which is how W4021 retires one family at a
        // time. The chart of a sheet nobody asked for is `skipped`.
        var considered = layout.PageMaps.Select(static map => map.SheetIndex).ToHashSet();
        loaded.ChartDetections.Report(report, workbook.Sheets, considered);

        // FS-01 §4.9, against the selection LAYOUT actually considered rather than a second reading
        // of --sheets: PageMaps carries one entry per sheet the stage walked, so a dialog or macro
        // sheet inside the selection is `unsupported` (exit 2) and one outside it is `skipped`.
        // A chartsheet is not this rule's: FS-03 §4.3 lays one out, and Chartsheets
        // recorded its F-LAY-chartsheet occurrences inside LAYOUT.
        UnrenderedSheets.Report(workbook.Sheets, considered, report);

        // FS-10 §2's zero-page refusal, both sentences of it, raised here rather than inside
        // SelectPages so that the report it leaves behind can be assembled first. It is the only
        // refusal in FS-10 §4's exit-3 row taken after LAYOUT, which is what makes it the only one
        // with anything to report: sheets[] for every sheet the run considered, and the two stage
        // timings the run actually measured. The `outputs` map is empty because nothing was written.
        if (layout.Ir.Pages.Count == 0)
        {
            RecordSheets(report, workbook, layout, outputs: null, written: !destination.IsNowhere);

            throw EmptyDocument(
                options,
                layout,
                new Timings(
                    (parsedAt - startedAt).TotalMilliseconds,
                    (laidOutAt - parsedAt).TotalMilliseconds,
                    RenderMs: 0,
                    governor.Elapsed.TotalMilliseconds));
        }

        // The document's own page count, taken before --pages narrows it: FS-07 §10.4's {page} and
        // {pages} are the workbook's numbering under this pipeline's documented fallback (FS-07
        // OPEN-20), so the count the names are expanded over is this one and not the selection's.
        int documentPages = layout.Ir.Pages.Count;
        DocumentIr document = SelectPages(layout, options, report, out IReadOnlyList<int> selectedPages);

        // ---- FS-00 §3 stage 7, and FS-12 §10's single write site. ----
        // Each arm prepares what only it needs before opening its bracket, and the bracket is taken
        // twice rather than once for that reason: FS-09 §2 has four timing fields for a pipeline
        // with more stages than that, so the subsetting — and the pattern expansion opposite it —
        // belongs to none of the three and is carried only by the total. Claiming either as render
        // time would be a number nothing measured.
        TimeSpan renderStartedAt;
        int pageCount;

        // FS-09 §2's sheets[].output, filled by the split arm and left empty by the other two: a run
        // that writes one document for the workbook has no per-sheet file to name, which is the null
        // that row carries.
        Dictionary<int, string> sheetOutputs = [];

        // FS-07 §11's images[] seam, for the raster back-end only: the PDF emitter takes its images
        // through §1's RegisterImage instead. One table for the whole run — a split run's documents
        // are partitions of one pagination and share one images[] (SplitDocuments), and §6's report
        // half is the run's rather than the page's — wired to the run's governor for FS-12 §7.4's
        // buffer registration and §11.2's pixel budget. The rasteriser references neither, which is
        // why both arrive as values on this table (FS-00 §4).
        PngImageTable? pictures = options.Format == OutputFormat.Png
            ? new PngImageTable(document.Images)
            {
                TrackNativeBytes = governor.AddTrackedNativeBytes,
                MaxImagePixels = governor.Limits.MaxImagePixels,
                Checkpoint = () => governor.Checkpoint(PipelineStage.Render),
            }
            : null;

        if (options.SplitSheets)
        {
            // FS-10 §2's --split-sheets, over the pages LAYOUT already produced. One pagination and
            // N documents, never N paginations: the sheets were laid out into one page list in
            // FS-03 §6.4's order, so a split is a partition of that list and every page keeps the
            // measurements, the fonts and the numbering (§11.3's &N is the workbook's) that the
            // undivided run gave it. Re-running LAYOUT per sheet would be a second answer to a
            // question already answered, and a slower one.
            //
            // The `!` is RequireSplittableRun's: a split run with no input file name was refused
            // before PARSE, three screens up, because the names are built from its stem.
            string inputFileName = request.Input.FileName!;
            List<SplitDocument> documents = SplitDocuments(layout, inputFileName, options.Format, report);

            renderStartedAt = governor.Elapsed;
            pageCount = governor.RunStage(PipelineStage.Render, () => WriteSplit(
                sheetOutputs,
                documents,
                options,
                destination,
                outputs,
                profile,
                fonts,
                shaper,
                report,
                pictures,
                inputFileName,
                instant,
                contentId,
                entropy,
                governor));
        }
        else if (options.Format == OutputFormat.Png)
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
                () => WritePages(
                    outputs,
                    destination,
                    document,
                    options.Dpi,
                    faces,
                    names,

                    // The `??` arm is unreachable and is a stated guard rather than a `!`, the same
                    // choice the two document arms make for the profile: the table above is built
                    // for exactly the format this arm serves.
                    pictures ?? throw new UnsupportedOutputFormatException(options.Format)));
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
                DocumentTitle.Of(document.Meta.Title, request.Input.FileName, report),
                $"{EngineInfo.Name} {RendlioBuild.Version}",
                EngineInfo.Name,
                instant,
                instant,
                DocumentId(contentId, entropy));

            renderStartedAt = governor.Elapsed;
            pageCount = governor.RunStage(PipelineStage.Render, () =>
            {
                Action checkpoint = () => governor.Checkpoint(PipelineStage.Render);
                using var emitter = new PdfSharpEmitter(document, PinnedFlate.Asking(checkpoint))
                {
                    TrackNativeBytes = governor.AddTrackedNativeBytes,
                    MaxImagePixels = governor.Limits.MaxImagePixels,
                    MaxPageContentBytes = governor.Limits.MaxPageContentBytes,
                };
                byte[] pdf = Play(document, emitter, meta, pdfProfile, payloads, checkpoint, page => SheetOf(layout, selectedPages[page - 1]));

                // FS-07 §12, on the bytes EndDoc returned and before they are written: the budget is
                // a report entry and never a refusal, so the same bytes go on to the scope either
                // way.
                PdfSizeBudget.Record(pdf, report);

                // FS-07 §7 row 5's report half, from the tally the emission kept. FS-07 §1 freezes
                // IPdfEmitter as "IR in, bytes out" and nothing on it reaches a ReportBuilder, so the
                // emitter counts at the moment of decision and the driver of the playback records it —
                // which is this. Read after EndDoc, which
                // IrPlayback.Play has called by the line above, and unconditional on the profile
                // because the count is zero for a Pdf17 document and Record says nothing about a
                // zero. The pairing with PdfSizeBudget.Record is the one PdfNotdefPlaceholders' own
                // remarks describe.
                PdfNotdefPlaceholders.Record(emitter.NotdefPlaceholders, report);

                // FS-07 §6's report half, from the decisions RegisterImage made — the same split as
                // the two lines above, and for the reason FS-07 §1 gives: the seam is IR in, bytes
                // out, so the emitter decides at the moment of decision and the driver of the
                // playback records it. Unconditional on the images[] table being non-empty, because
                // Record says nothing about an empty list.
                PdfImageReport.Record(emitter.ImageOutcomes, report);

                if (!destination.IsNowhere)
                {
                    Write(outputs, destination, pdf, document);
                }

                return document.Pages.Count;
            });
        }

        TimeSpan renderedAt = governor.Elapsed;

        if (pictures is not null)
        {
            // FS-07 §6's report half, from the tallies the rasterisation kept. §10's raster seam
            // hands back a surface and reaches no ReportBuilder — the same freeze §1 puts on the
            // PDF emitter — so the driver of the rasterisation records what it decided, which is
            // this. Unconditional on whether any image drew: Record says nothing about an empty
            // list. The pairing is PdfSizeBudget.Record's and PdfNotdefPlaceholders.Record's in the
            // PDF arm above.
            PngImageReport.Record(pictures, report);
        }

        RecordSheets(report, workbook, layout, sheetOutputs, written: !destination.IsNowhere);
        if (destination.IsNowhere)
        {
            // FS-09 §5's one occurrence of its own: the workbook was checked to the end.
            report.Add(
                Features.F_PARSE_Diagnose,
                FeatureStatus.Rendered,
                ReportLocation.ForObject(null, loaded.WorkbookPart));
        }

        return context.Envelope with
        {
            // FS-09 §2 counts the pages that were written.
            PageCount = destination.IsNowhere ? 0 : pageCount,

            // FS-11 §2.7 (h): "the caller folds it into the envelope's formula block", and the
            // object is present whenever the engine was asked for something — absent, and the
            // report is the one this engine produced before §2.7 existed, byte for byte. Read
            // after LAYOUT because that is the stage that asks.
            Formulas = loaded.Formulas with { ExpressionEvaluator = expressions.ExpressionEvaluator },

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
    /// FS-10 §2's three <c>--split-sheets</c> refusals, checked against the request alone.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="request">The run's request, for the input's file name.</param>
    /// <param name="destination">Where the run's outputs go.</param>
    /// <exception cref="SplitSheetsRefusedException">The run cannot be split.</exception>
    /// <remarks>
    /// In §2's own order, which is the order a user meets them in: where the documents would go,
    /// then which pages of which document, then what they would be called.
    /// </remarks>
    private static void RequireSplittableRun(
        ConvertOptions options,
        ConversionRequest request,
        ConversionDestination destination)
    {
        if (destination.Directory is null)
        {
            throw SplitSheetsRefusedException.DestinationIsNotADirectory();
        }

        if (!string.Equals(options.Pages, ConvertOptions.AllPages, StringComparison.Ordinal))
        {
            throw SplitSheetsRefusedException.WithPageSelection(options.Pages);
        }

        if (request.Input.FileName is null)
        {
            throw SplitSheetsRefusedException.StemUnavailable();
        }

        if (destination.IrPath is not null)
        {
            throw SplitSheetsRefusedException.WithIrDestination();
        }
    }

    /// <summary>
    /// FS-10 §2's <c>--range</c>, parsed against the workbook that was read.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="workbook">The workbook PARSE produced.</param>
    /// <returns>Every override, in the order the occurrences were given; empty when there are none.</returns>
    /// <exception cref="PrintRangeRefusedException">
    /// An occurrence is not FS-01 §4.6's grammar, or its qualifier names no sheet of the workbook, or
    /// a chart sheet.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Through <see cref="DefinedNameGrammar"/> and never a second parser</b>, which is what makes
    /// FS-10 §2's "the value is FS-01 §4.6's reference-union grammar" a fact rather than a
    /// resemblance: <c>--range "Summary!A1:H40"</c> is admissible exactly when the same text stored
    /// in an <c>_xlnm.Print_Area</c> is, and FS-03 §4.1 then treats the two identically because they
    /// arrive as the same <see cref="NameArea"/> list.
    /// </para>
    /// <para>
    /// <b>The order is flattened and kept.</b> One occurrence may carry a comma union, so the
    /// occurrences are concatenated in the order they were typed and each union's members keep
    /// theirs — which is the order FS-03 §4.1 paginates a sheet's areas in, and the reason FS-10
    /// §7.1 echoes this row as typed.
    /// </para>
    /// <para>
    /// <b>The first bad occurrence, not all of them</b>, for <see cref="RequireKnownSheets"/>'
    /// reason: FS-10 §4's exit-3 row asks for "exactly what and the remedy", and a user fixes them
    /// one run at a time either way.
    /// </para>
    /// </remarks>
    private static List<NameArea> PrintRanges(ConvertOptions options, WorkbookModel workbook)
    {
        if (options.Ranges.Count == 0)
        {
            return [];
        }

        List<NameArea> resolved = [];

        foreach (string range in options.Ranges)
        {
            if (!DefinedNameGrammar.TryParse(range, out IReadOnlyList<NameArea>? areas))
            {
                throw PrintRangeRefusedException.Unparseable(range);
            }

            foreach (NameArea area in areas)
            {
                Sheet sheet = workbook.Sheets.FirstOrDefault(
                        candidate => string.Equals(candidate.Name, area.Sheet, StringComparison.Ordinal))
                    ?? throw PrintRangeRefusedException.UnknownSheet(range, area.Sheet);

                // A chart sheet has no cells, so no rectangle of them can be what prints of it.
                if (sheet.Kind == SheetKind.Chartsheet)
                {
                    throw PrintRangeRefusedException.Chartsheet(range, area.Sheet);
                }

                resolved.Add(area);
            }
        }

        return resolved;
    }

    /// <summary>
    /// FS-10 §2's <c>--active-sheet</c>, resolved against the workbook that was read.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="workbook">The workbook PARSE produced.</param>
    /// <returns>
    /// The index LAYOUT selects on, or <see langword="null"/> for a run that did not pass the flag.
    /// </returns>
    /// <exception cref="ActiveSheetOutOfRangeException">
    /// <c>@activeTab</c> names no sheet of the workbook.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <c>WorkbookModel.ActiveTab</c> is recorded verbatim, including a stale value that names no
    /// sheet, so this is where such a workbook is refused — and only for a run that asked, which is
    /// what keeps a stale index free for every other conversion.
    /// </para>
    /// <para>
    /// <b>The sheet list is asked, never indexed</b> — <see cref="Sheet.Index"/>'s own rule, and the
    /// shape <see cref="RequireKnownSheets"/> uses one flag over. <c>@activeTab</c> is a position in
    /// <c>workbook.xml</c>'s <c>sheets</c> element, which is what that member carries and <em>not</em>
    /// a position in <see cref="WorkbookModel.Sheets"/>: the two differ exactly where FS-01
    /// <b>OPEN-20</b> says they do, because a schema-invalid <c>sheet</c> element is dropped with its
    /// position deliberately left standing. A bounds check against <c>Sheets.Count</c> would refuse a
    /// real sheet past that gap and admit the gap itself — and the admitted one would then reach
    /// LAYOUT, select nothing, and be refused a pagination later by the wrong sentence. This guard
    /// and <c>LayoutEngine.Selected</c> answer one question one way.
    /// </para>
    /// </remarks>
    private static int? ActiveSheetIndex(ConvertOptions options, WorkbookModel workbook)
    {
        if (!options.ActiveSheet)
        {
            return null;
        }

        int activeTab = workbook.ActiveTab;
        if (!workbook.Sheets.Any(sheet => sheet.Index == activeTab))
        {
            throw new ActiveSheetOutOfRangeException(activeTab, workbook.Sheets.Count);
        }

        return activeTab;
    }

    /// <summary>
    /// FS-09 §2's <c>sheets[]</c>: one row per sheet of the workbook, in workbook order.
    /// </summary>
    /// <param name="report">The accumulator.</param>
    /// <param name="workbook">The workbook PARSE produced.</param>
    /// <param name="layout">What LAYOUT produced, for each sheet's <c>printed</c>.</param>
    /// <param name="outputs">
    /// Sheet index → the document its pages were written as, for a <c>--split-sheets</c> run.
    /// <see langword="null"/> or empty for every other run, whose rows carry no <c>output</c>.
    /// </param>
    /// <param name="written">
    /// Whether the run writes its pages. One that does not states no <c>pages</c>, as
    /// <c>pages.count</c>, which the rows sum to, is 0.
    /// </param>
    /// <remarks>
    /// Every sheet of the workbook and not only the selected ones — FS-09 §2's own example lists an
    /// unprinted sheet as <c>printed: false</c> rather than omitting it. A sheet LAYOUT never
    /// considered has no page map and is therefore not printed, which is the honest answer for a
    /// hidden sheet the default selection skipped and for one <c>--sheets</c> excluded; <c>hidden</c>
    /// beside it is what distinguishes those two, and is what makes FS-10 §2's ruling on
    /// ~~OPEN-18(a)~~ readable — a row with both flags true is a hidden sheet that was named and
    /// printed. The same page map carries <c>pages</c> since FS-09 §2's amendment of 2026-11-27, so
    /// the row's count and its <c>printed</c> are read from one lookup rather than two.
    /// </remarks>
    private static void RecordSheets(
        ReportBuilder report,
        WorkbookModel workbook,
        LayoutResult layout,
        Dictionary<int, string>? outputs,
        bool written)
    {
        foreach (Sheet sheet in workbook.Sheets)
        {
            SheetPageMap? map = Map(layout, sheet.Index);

            // `pages` is null for a sheet LAYOUT never considered and a number for every sheet it
            // did — including 0 for one that printed nothing, which is the same fact `printed:
            // false` states and is measured rather than assumed (FS-03 §13's SheetPageMap.PageCount
            // is "0 exactly when Printed is false"). A sheet with no page map has no pagination
            // behind it at all, so it carries no count rather than a zero somebody could read as
            // one.
            int? pages = written ? map?.PageCount : null;
            report.AddSheet(new SheetEntry(sheet.Name, sheet.Index, map?.Printed ?? false, pages)
            {
                Hidden = sheet.Visibility != SheetVisibility.Visible,
                Output = outputs is not null && outputs.TryGetValue(sheet.Index, out string? output)
                    ? output
                    : null,
            });
        }
    }

    /// <summary>
    /// FS-10 §2's zero-page refusal, and which of its two sentences this run has earned.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="layout">What LAYOUT produced, for how many sheets the selection admitted.</param>
    /// <param name="measured">What the run measured before the refusal.</param>
    /// <returns>The refusal to throw.</returns>
    /// <remarks>
    /// <para>
    /// A run that stated a selection — <c>--sheets</c> or <c>--active-sheet</c> — narrowed something
    /// to nothing, and must not be told its workbook is empty; a run that stated none has a workbook
    /// with nothing anywhere to print, which is FS-10 <b>OPEN-19</b>'s own case.
    /// </para>
    /// <para>
    /// <b><c>--range</c> is deliberately not in the test</b>, and the reason is what it does rather
    /// than what it can produce: an override changes what a sheet prints, never whether it was
    /// selected. A <c>--range</c> run's set of considered sheets is the one the workbook or the other
    /// two flags gave it, so "this workbook has nothing to print" stays the honest sentence for a run
    /// that stated no selection — even though an override <em>can</em> paginate to nothing, which is
    /// FS-03 §4.1's whole-axis intersection rule (a member whose intersection with the sheet's cells
    /// is empty yields no rectangle at all) reached through §4.6's grammar rather than through a
    /// stored print area.
    /// </para>
    /// </remarks>
    private static ConversionRefusedException EmptyDocument(
        ConvertOptions options,
        LayoutResult layout,
        Timings measured) =>
        options.Sheets is not null || options.ActiveSheet
            ? new EmptySelectionException(layout.PageMaps.Count) { Measured = measured }
            : new NoPrintableContentException { Measured = measured };

    /// <summary>
    /// FS-10 §2's <c>--pages</c>, applied where §2 says it applies: after pagination.
    /// </summary>
    /// <param name="layout">The document LAYOUT produced, and which of its pages are whose.</param>
    /// <param name="options">The run's options.</param>
    /// <param name="report">The run's accumulator, for the jumps to a page that is left out.</param>
    /// <param name="pageNumbers">
    /// Which pages of the document survived, 1-based and in the order they are returned in
    /// — the whole document for <c>all</c>. FS-07 §10.4's <c>{page}</c> is this number under the
    /// fallback FS-07 <b>OPEN-20</b> records, so the naming arm needs it and cannot recover it from
    /// the narrowed document, whose pages have lost their position.
    /// </param>
    /// <returns>The document itself for <c>all</c>, or a copy carrying only the selected pages.</returns>
    /// <exception cref="PageSelectionOutOfRangeException">The selection names a page the document has not got (FS-10 OPEN-10).</exception>
    /// <remarks>
    /// <para>
    /// <b>The zero-page case is answered before this is called, and not here.</b> It is a fact about
    /// the document rather than about what was selected within it — so <c>--pages all</c> and
    /// <c>--pages 3</c> on a workbook that paginates to nothing get the same sentence, the one naming
    /// the cause, and the other order would tell a user who wrote <c>--pages 3</c> that page 3 is
    /// missing from a document that has no pages at all. The caller takes it at the LAYOUT boundary,
    /// where FS-10 §2's two zero-page refusals can still carry the report they owe: <c>sheets[]</c>
    /// for every sheet considered and the two stage timings the run measured. A second copy of the
    /// check here could only throw without those, which is the shape §2's paragraph forbids.
    /// </para>
    /// <para>
    /// <b><c>fonts[]</c> is not narrowed with the pages, deliberately.</b> The ids on every
    /// <c>IrTextOp</c> index that array (FS-08 §3), so dropping an entry would renumber the rest and
    /// silently repoint every remaining run at another face. A selection that drops the only page
    /// using a face therefore embeds a subset nothing draws — larger than it needs to be, and not a
    /// rendering deviation: FS-07 §7 row 4 requires every declared font embedded, and the glyph
    /// union FS-06 §11.1 subsets from is the <em>conversion's</em> (FS-06 OPEN-18), not the
    /// document's. <b><c>images[]</c> is not narrowed either</b>, for the same reason: the ids on
    /// every <c>IrImageOp</c> index it. The PDF writes an XObject only for a picture a page draws, and
    /// the report's rows about pictures are the workbook's, whichever pages were asked for.
    /// </para>
    /// </remarks>
    private static DocumentIr SelectPages(
        LayoutResult layout,
        ConvertOptions options,
        ReportBuilder report,
        out IReadOnlyList<int> pageNumbers)
    {
        DocumentIr ir = layout.Ir;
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
        return KeepPages(layout, [.. pages.Select(static page => page - 1)], report);
    }

    /// <summary>
    /// Some of a run's pages as a document. A link that jumps to a page which is not among them is taken
    /// away and reported at the sheet it is on (FS-03 §15.1).
    /// </summary>
    /// <param name="layout">The run's document, and which of its pages are whose.</param>
    /// <param name="pages">The pages to keep, as 0-based indexes.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <returns>The document of those pages.</returns>
    private static DocumentIr KeepPages(LayoutResult layout, IReadOnlyList<int> pages, ReportBuilder report)
    {
        DocumentIr kept = IrLinks.WithPages(layout.Ir, pages, out IReadOnlyList<int> lost);
        foreach (int page in lost)
        {
            report.Add(
                Features.F_PARSE_Hyperlinks,
                FeatureStatus.Skipped,
                ReportLocation.ForSheet(SheetOf(layout, page + 1)),
                HyperlinkDetails.LeadsNowhere);
        }

        return kept;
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
                    subset.GlyphCount,
                    subset.Synthetic,
                    subset.Descriptor));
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
            outputs.WriteWhole(path, pdf);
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
    /// <param name="images">
    /// FS-07 §11's <c>images[]</c> seam for this conversion — the run's one table, so that FS-07
    /// §6's report half covers every page and not the last one.
    /// </param>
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
    /// rasteriser, and <c>Rendlio.Text</c> — and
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
        IReadOnlyList<string> names,
        PngImageTable images)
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
            using SKSurface surface = PngRasteriser.RasterisePage(
                document.Pages[page],
                dpi,
                faces,
                images);

            byte[] png = PngEncoding.Encode(surface);

            outputs.Write(Path.Combine(directory, names[page]), stream => stream.Write(png));
        }

        WriteIr(outputs, destination, document);
        return document.Pages.Count;
    }

    /// <summary>
    /// FS-10 §2's <c>--split-sheets</c>: the pages LAYOUT produced, partitioned into one document
    /// per selected sheet that printed, each already carrying the name it will be written under.
    /// </summary>
    /// <param name="layout">What LAYOUT produced — the one page list and the page map per sheet.</param>
    /// <param name="inputFileName">The input's file name; the <c>{stem}</c> every document is named from.</param>
    /// <param name="format">The run's format, which decides whether the name carries an extension.</param>
    /// <param name="report">The run's accumulator, for the jumps from one document into another.</param>
    /// <returns>One entry per document, in FS-03 §4.3's walk order — the workbook's.</returns>
    /// <remarks>
    /// <para>
    /// <b>A partition of one pagination, never N paginations.</b> FS-03 §6.4 concatenates each
    /// selected sheet's pages into one list in the walk's order, and
    /// <see cref="SheetPageMap.PageCount"/> is how many of them each sheet contributed — so the
    /// boundaries are a running offset and nothing has to be laid out twice. Every page keeps the
    /// measurements, the font ids and the §11.3 numbering the undivided run gave it, which is what
    /// makes a split document a slice of the whole rather than a different rendering of it.
    /// </para>
    /// <para>
    /// <b>A sheet that printed nothing yields no document</b>, and is not an error: FS-10 §2 refuses
    /// the run only when <em>no</em> sheet did. Its offset still advances by its page count, which
    /// is zero, so the arithmetic needs no special case.
    /// </para>
    /// <para>
    /// <c>fonts[]</c> is not narrowed with the pages, for <see cref="SelectPages"/>' reason: the ids
    /// on every <c>IrTextOp</c> index that array (FS-08 §3), so dropping an entry would renumber the
    /// rest and repoint every remaining run at another face. Each document therefore declares the
    /// conversion's faces, which is also what FS-06 §11.1's union subsets.
    /// </para>
    /// </remarks>
    private static List<SplitDocument> SplitDocuments(
        LayoutResult layout,
        string inputFileName,
        OutputFormat format,
        ReportBuilder report)
    {
        string stem = Path.GetFileNameWithoutExtension(inputFileName);
        List<SplitDocument> documents = [];
        int offset = 0;

        foreach (SheetPageMap map in layout.PageMaps)
        {
            if (map.PageCount > 0)
            {
                documents.Add(new SplitDocument(
                    map.SheetIndex,
                    map.SheetName,
                    SplitName(stem, map),
                    format == OutputFormat.Png ? null : PdfExtension,
                    KeepPages(layout, [.. Enumerable.Range(offset, map.PageCount)], report)));
            }

            offset += map.PageCount;
        }

        return documents;
    }

    /// <summary>
    /// FS-10 §2's name for one split document, without an extension:
    /// <c>{stem}-{NN}-{sheet}</c>.
    /// </summary>
    /// <param name="stem">The input file name's stem.</param>
    /// <param name="map">The sheet's page map, for its workbook index and its name.</param>
    /// <returns>The name.</returns>
    /// <remarks>
    /// <para>
    /// <b>The workbook's index and not the selection's position</b>, so a document's name does not
    /// move when the selection changes — <c>--sheets Data</c> and a whole-workbook split write the
    /// same file for <c>Data</c>. Zero-padded to at least two digits, which orders the directory
    /// the way the workbook does for every workbook up to a hundred sheets and does not truncate
    /// past it.
    /// </para>
    /// <para>
    /// <b>The sheet name is sanitised and never dropped.</b> A sheet name is the only part of this
    /// that a workbook controls, so every character a file system may refuse becomes <c>_</c> — the
    /// nine <c>\ / : * ? " &lt; &gt; |</c> and everything below U+0020 — and a trailing run of
    /// spaces and dots is removed, which Windows would otherwise strip itself and leave two names
    /// colliding. Nothing else is touched: replacing every non-ASCII character would map a Japanese
    /// workbook's sheets onto one name, and the index prefix already makes collisions impossible.
    /// A name with nothing left takes the whole segment with it, so <c>{stem}-{NN}</c> is a
    /// complete name rather than one ending in a separator.
    /// </para>
    /// </remarks>
    private static string SplitName(string stem, SheetPageMap map)
    {
        string sheet = Sanitise(map.SheetName);

        return sheet.Length == 0
            ? $"{stem}-{map.SheetIndex.ToString(SplitIndexFormat, CultureInfo.InvariantCulture)}"
            : $"{stem}-{map.SheetIndex.ToString(SplitIndexFormat, CultureInfo.InvariantCulture)}-{sheet}";
    }

    /// <summary>A sheet name with the characters a file name may not carry replaced by <c>_</c>.</summary>
    /// <param name="name">The sheet name, verbatim from the model.</param>
    /// <returns>The sanitised name, possibly empty.</returns>
    /// <remarks>
    /// The set is spelled out rather than taken from <see cref="Path.GetInvalidFileNameChars"/>,
    /// which differs between Windows and Unix: a name this run produces must not depend on the host
    /// it ran on (FS-00 §3 R4), or the same command line would write two different directories on
    /// two machines.
    /// </remarks>
    private static string Sanitise(string name)
    {
        char[] sanitised = new char[name.Length];
        for (int index = 0; index < name.Length; index++)
        {
            char character = name[index];
            sanitised[index] = character < ' ' || ReservedNameChars.Contains(character)
                ? '_'
                : character;
        }

        return new string(sanitised).TrimEnd(' ', '.');
    }

    /// <summary>
    /// Writes one document per selected sheet into the destination directory — FS-10 §2's
    /// <c>--split-sheets</c>, through FS-12 §10's one scope.
    /// </summary>
    /// <param name="sheetOutputs">Sheet index → written file name, filled here for FS-09 §2's <c>sheets[].output</c>.</param>
    /// <param name="documents">The partition <see cref="SplitDocuments"/> produced.</param>
    /// <param name="options">The run's effective options.</param>
    /// <param name="destination">Where the set belongs — a directory, checked before PARSE.</param>
    /// <param name="scope">The run's scope. Never committed here (FS-12 §10 item 2).</param>
    /// <param name="profile">The FS-07 §7 profile for a PDF-family run, or <see langword="null"/> for a raster one.</param>
    /// <param name="fonts">The conversion's FS-06 §1 resolver.</param>
    /// <param name="shaper">The conversion's FS-06 §6 shaper, for §11.1's glyph union.</param>
    /// <param name="report">The accumulator.</param>
    /// <param name="images">
    /// FS-07 §11's <c>images[]</c> seam for a raster run, or <see langword="null"/> for a
    /// PDF-family one, which takes its images through §1's <c>RegisterImage</c> instead. One table
    /// for the set: these documents are a partition of one pagination and share one
    /// <c>images[]</c>, so §6's report half is the run's.
    /// </param>
    /// <param name="inputFileName">The input's file name, which FS-07 §9's Title falls back to.</param>
    /// <param name="instant">The run's FS-07 §8.6 timestamp.</param>
    /// <param name="contentId">§8.2's digest for a deterministic run, or <see langword="null"/>.</param>
    /// <param name="entropy">§8.6's host bytes for a non-deterministic PDF run, or <see langword="null"/>.</param>
    /// <param name="governor">The run's governor, which the PDF arm's image decodes are registered with.</param>
    /// <returns>How many pages the whole set carries — FS-09 §2's <c>pages.count</c> for a split run.</returns>
    /// <exception cref="SplitSheetsRefusedException">The destination is not a directory, or the raster pattern names no document.</exception>
    /// <remarks>
    /// <para>
    /// <b>Nothing is promoted here and nothing may be.</b> Every document goes to its own
    /// <c>.rendlio-partial</c> file and the whole set is renamed by the commit above this pipeline
    /// or by nothing at all, which is FS-12 §10 item 2 applied to a set of documents rather than a
    /// set of pages. A run that fails on the fourth sheet leaves the directory as it found it.
    /// </para>
    /// <para>
    /// <b>The subset is computed once for the set, not once per document.</b> FS-06 §11.1's union is
    /// the <em>conversion's</em> (FS-06 OPEN-18), and every split document declares the conversion's
    /// <c>fonts[]</c>, so one subset is the correct one for all of them — and computing it per
    /// document would subset the same faces N times to the same bytes.
    /// </para>
    /// <para>
    /// <b><c>--emit-ir</c> is not written here and cannot have been asked for.</b> FS-10 §2 gives
    /// that flag one path and a split run has N display lists, so the pair is refused before PARSE
    /// (<see cref="SplitSheetsRefusedException.WithIrDestination"/>) rather than silently dropping
    /// the flag or picking a document for it.
    /// </para>
    /// </remarks>
    private static int WriteSplit(
        Dictionary<int, string> sheetOutputs,
        IReadOnlyList<SplitDocument> documents,
        ConvertOptions options,
        ConversionDestination destination,
        PartialOutputScope scope,
        PdfProfile? profile,
        FontResolver fonts,
        TextShaper shaper,
        ReportBuilder report,
        PngImageTable? images,
        string inputFileName,
        DateTimeOffset instant,
        byte[]? contentId,
        byte[]? entropy,
        ResourceGovernor governor)
    {
        string directory = destination.Directory
            ?? throw SplitSheetsRefusedException.DestinationIsNotADirectory();

        return options.Format == OutputFormat.Png
            ? WriteSplitPages(
                documents,
                options,
                directory,
                scope,
                fonts,

                // The `??` arm is unreachable and is a stated guard rather than a `!`, for the
                // reason the profile below gives from the other side: the caller builds the table
                // for exactly the format this arm serves.
                images ?? throw new UnsupportedOutputFormatException(options.Format))
            : WriteSplitDocuments(
                sheetOutputs,
                documents,
                options,
                directory,
                scope,

                // The `??` arm is unreachable and is a stated guard rather than a `!`, the same
                // choice the undivided PDF arm makes and for its reason: `png` is the only format
                // Profile maps to no profile, and the arm above took it.
                profile ?? throw new UnsupportedOutputFormatException(options.Format),
                fonts,
                shaper,
                report,
                inputFileName,
                instant,
                DocumentId(contentId, entropy),
                governor);
    }

    /// <summary>
    /// Writes one document. A page of it that outgrows <see cref="ResourceLimits.MaxPageContentBytes"/> ends the run as
    /// every other limit does (FS-12 §5): the emitter knows no limits of a run, and no sheets.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="emitter">Its emitter.</param>
    /// <param name="meta">What it says of itself.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="payloads">The subset of each font.</param>
    /// <param name="checkpoint">What the playback asks the governor with.</param>
    /// <param name="sheetOf">The name of the sheet that a page of the document is of; pages are numbered from 1.</param>
    /// <returns>The bytes of the file.</returns>
    /// <exception cref="ResourceLimitException">The content of a page has more bytes than it may: W8116, exit 4.</exception>
    private static byte[] Play(
        DocumentIr document,
        PdfSharpEmitter emitter,
        PdfDocMeta meta,
        PdfProfile profile,
        IReadOnlyDictionary<int, PdfFontPayload> payloads,
        Action checkpoint,
        Func<int, string> sheetOf)
    {
        try
        {
            return IrPlayback.Play(document, emitter, meta, profile, payloads, checkpoint);
        }
        catch (PdfPageContentException large)
        {
            throw ResourceLimitException.At(
                ReportLocation.ForSheet(sheetOf(large.Page)), LimitKind.PageContent, large.Page, large.MaxBytes);
        }
    }

    /// <summary>The name of the sheet that a page of the run is of.</summary>
    /// <param name="layout">The run's pages, and which of them are whose.</param>
    /// <param name="page">The page's number among all of them, from 1.</param>
    private static string SheetOf(LayoutResult layout, int page)
    {
        int next = 0;
        return layout.PageMaps.First(map => page <= (next += map.PageCount)).SheetName;
    }

    /// <summary>The PDF-family arm of <see cref="WriteSplit"/>: one document per sheet.</summary>
    private static int WriteSplitDocuments(
        Dictionary<int, string> sheetOutputs,
        IReadOnlyList<SplitDocument> documents,
        ConvertOptions options,
        string directory,
        PartialOutputScope scope,
        PdfProfile profile,
        FontResolver fonts,
        TextShaper shaper,
        ReportBuilder report,
        string inputFileName,
        DateTimeOffset instant,
        byte[] runId,
        ResourceGovernor governor)
    {
        IReadOnlyDictionary<int, PdfFontPayload> payloads = Payloads(fonts, shaper, report);
        Action checkpoint = () => governor.Checkpoint(PipelineStage.Render);
        int pages = 0;

        // FS-07 §9 resolves one Title from --title or the input's stem, and both are facts about the run
        // rather than about a sheet — so every document of a split run carries the same Title, which is
        // what §9 says and not a choice made here.
        string? title = DocumentTitle.Of(documents.Count == 0 ? null : documents[0].Document.Meta.Title, inputFileName, report);

        foreach (SplitDocument split in documents)
        {
            string fileName = split.FileName;

            var meta = new PdfDocMeta(
                title,
                $"{EngineInfo.Name} {RendlioBuild.Version}",
                EngineInfo.Name,
                instant,
                instant,
                SplitDocumentId(runId, fileName));

            byte[] pdf;
            using (var emitter = new PdfSharpEmitter(split.Document, PinnedFlate.Asking(checkpoint))
            {
                TrackNativeBytes = governor.AddTrackedNativeBytes,
                MaxImagePixels = governor.Limits.MaxImagePixels,
                MaxPageContentBytes = governor.Limits.MaxPageContentBytes,
            })
            {
                pdf = Play(split.Document, emitter, meta, profile, payloads, checkpoint, _ => split.SheetName);

                PdfSizeBudget.Record(pdf, report);
                PdfNotdefPlaceholders.Record(emitter.NotdefPlaceholders, report);
                PdfImageReport.Record(emitter.ImageOutcomes, report);
            }

            scope.WriteWhole(Path.Combine(directory, fileName), pdf);

            sheetOutputs[split.SheetIndex] = fileName;
            pages += split.Document.Pages.Count;
        }

        return pages;
    }

    /// <summary>
    /// The raster arm of <see cref="WriteSplit"/>: FS-07 §10's one file per page, once per document,
    /// with <c>{stem}</c> standing for the document rather than for the input.
    /// </summary>
    private static int WriteSplitPages(
        IReadOnlyList<SplitDocument> documents,
        ConvertOptions options,
        string directory,
        PartialOutputScope scope,
        FontResolver fonts,
        PngImageTable images)
    {
        if (!options.PngPattern.Contains(PngNamePattern.StemToken, StringComparison.Ordinal))
        {
            throw SplitSheetsRefusedException.PngPatternNeedsStem(options.PngPattern);
        }

        var faces = new ResolverFaceSource(fonts);
        int pages = 0;

        foreach (SplitDocument split in documents)
        {
            // Expanded per document, because §10.4's {page} and {pages} number the pages of a
            // document and each of these is one. Every name is taken: --pages is refused with this
            // flag (OPEN-25), so a split document has no selection within it to narrow by.
            if (!PngNamePattern.TryExpand(
                options.PngPattern,
                split.FileName,
                split.Document.Pages.Count,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error))
            {
                throw new PngNamePatternRefusedException(options.PngPattern, error);
            }

            for (int page = 0; page < split.Document.Pages.Count; page++)
            {
                using SKSurface surface = PngRasteriser.RasterisePage(
                    split.Document.Pages[page],
                    options.Dpi,
                    faces,
                    images);

                byte[] png = PngEncoding.Encode(surface);
                scope.Write(Path.Combine(directory, names[page]), stream => stream.Write(png));
            }

            pages += split.Document.Pages.Count;
        }

        return pages;
    }

    /// <summary>
    /// The sixteen bytes one document of a split run carries as its FS-07 §8 <c>/ID</c> —
    /// <b>FS-10 OPEN-26</b>'s documented fallback.
    /// </summary>
    /// <param name="runId">Exactly what §8.2 or §8.6 produced for the run.</param>
    /// <param name="fileName">The document's own file name.</param>
    /// <returns>Exactly <see cref="PdfDocMeta.DocumentIdLength"/> bytes.</returns>
    /// <remarks>
    /// §8 derives one id per run and this flag writes several documents, so the run's id alone would
    /// go into every one of them and leave a directory of PDFs no archival consumer can tell apart.
    /// Folding the file name in adds no new input — it is a function of the input stem, the sheet's
    /// workbook index and its name — so a deterministic split run stays byte-reproducible, and two
    /// documents can collide only if they are the same file.
    /// </remarks>
    private static byte[] SplitDocumentId(byte[] runId, string fileName)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(runId);
        hash.AppendData(Encoding.UTF8.GetBytes(fileName));
        return [.. hash.GetHashAndReset().Take(PdfDocMeta.DocumentIdLength)];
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
                "the layout IR is not valid: "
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
    /// <para>
    /// The refusal is <b>FS-02 OPEN-26</b>'s and is reached only by a host that skipped its own
    /// check — FS-10 §2's reader refuses an unsupported tag with exit 3 before a run begins.
    /// Deliberately not a <see cref="ConversionRefusedException"/>: those are refusals of a run this
    /// pipeline could otherwise have made, and this is a value that never passed the boundary owning
    /// it, which is the same standing <see cref="ConversionEngine.Convert"/> already gives an
    /// undeclared format or recalculation mode.
    /// </para>
    /// <para>
    /// <b>Assembly-visible rather than private</b>, because <see cref="WorkbookInspection"/> resolves
    /// the same row for FS-09 §5's format-code pass (RE-1458). One implementation, so the code a
    /// <c>diagnose</c> compiles and the code a <c>convert</c> compiles cannot be resolved under two
    /// cultures — the reason <c>CfReferenceDate.Resolve</c> is shared by the same two pipelines.
    /// </para>
    /// </remarks>
    internal static CultureSpec RenderCulture(ConvertOptions options) =>
        EngineCultures.TryGet(options.Culture, out CultureSpec? culture)
            ? culture
            : throw new ArgumentException(
                $"'{options.Culture}' is not an engine culture. FS-02 §15.4's snapshot carries "
                + string.Join(", ", EngineCultures.SupportedTags)
                + ", matched exactly and case-sensitively.",
                nameof(options));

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

    /// <summary>
    /// What LAYOUT recorded for one sheet — FS-09 §2's <c>sheets[].printed</c> and, since the
    /// amendment of 2026-11-27, its <c>sheets[].pages</c>.
    /// </summary>
    /// <param name="layout">What LAYOUT produced.</param>
    /// <param name="sheetIndex">The sheet's index in the workbook.</param>
    /// <returns>The sheet's page map, or null when LAYOUT never considered it.</returns>
    /// <remarks>
    /// Keyed on <c>SheetPageMap.SheetIndex</c> and never on this entry's position: FS-03 §13 makes
    /// the maps the selection's order and the index the workbook's, and the two coincide only while
    /// nothing is excluded.
    /// </remarks>
    private static SheetPageMap? Map(LayoutResult layout, int sheetIndex) =>
        layout.PageMaps.FirstOrDefault(map => map.SheetIndex == sheetIndex);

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

    /// <summary>FS-10 §7.1's "a null here is a defect" row.</summary>
    /// <param name="options">The run's effective options.</param>
    /// <returns>
    /// The resolved <c>--reference-date</c>, so that what proved it non-null is what hands it on —
    /// a caller re-reading <see cref="ConvertOptions.ReferenceDate"/> afterwards would be holding a
    /// <c>DateOnly?</c> the compiler still asks it to branch on, and a branch nothing can enter is
    /// what <see cref="ReferenceDateTime"/>'s remarks describe going wrong.
    /// </returns>
    /// <exception cref="InvalidOperationException">The row is unresolved.</exception>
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

    /// <summary>
    /// One document of a <c>--split-sheets</c> run: which sheet it is, what it is called, and the
    /// slice of the run's pages it carries.
    /// </summary>
    /// <param name="SheetIndex">
    /// The sheet's index in the workbook — the key FS-09 §2's <c>sheets[].output</c> is filled by,
    /// and what <see cref="Name"/> carries in its second segment.
    /// </param>
    /// <param name="SheetName">The sheet's name, for the report.</param>
    /// <param name="Name">The document's name without an extension, FS-10 §2's <c>{stem}-{NN}-{sheet}</c>.</param>
    /// <param name="Extension">
    /// <c>.pdf</c> for a PDF-family run, or <see langword="null"/> for a raster one — where the
    /// document is not a file at all and <see cref="Name"/> is what <c>--png-pattern</c>'s
    /// <c>{stem}</c> stands for.
    /// </param>
    /// <param name="Document">
    /// The pages this sheet contributed, as a document: the run's <c>DocumentIr</c> with its page
    /// list narrowed and everything else — <c>meta</c>, <c>fonts[]</c> — left whole.
    /// </param>
    private sealed record SplitDocument(
        int SheetIndex,
        string SheetName,
        string Name,
        string? Extension,
        DocumentIr Document)
    {
        /// <summary>What the document is written as, extension included where it has one.</summary>
        internal string FileName => Extension is null ? Name : Name + Extension;
    }

    /// <summary>Names the charts of a run that ends before LAYOUT has said which of them it draws (FS-05 §12).</summary>
    private sealed class UnfinishedCharts(ChartDetectionLedger charts, ReportBuilder report) : IDisposable
    {
        public void Dispose() => charts.ReportUnfinished(report);
    }
}
