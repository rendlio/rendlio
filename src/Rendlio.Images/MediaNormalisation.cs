using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images;

/// <summary>
/// FS-01 §2.1's images module: the pass that turns a workbook's anchored pictures into the media
/// table <see cref="WorkbookModel.Media"/> carries — JPEG and PNG verbatim, BMP, GIF and TIFF
/// transcoded to PNG — under FS-12 §11's image guards.
/// </summary>
/// <remarks>
/// <para><b>What it admits.</b> Both halves of §2.1's codec rule, for a part reached from a
/// <c>drawing</c> part through an anchored <c>xdr:pic</c> that prints. The pass-through half — a JPEG
/// or a PNG, the two payloads FS-08 §3's IR takes verbatim — is copied out of the container
/// unchanged: no pixel is decoded, nothing is re-encoded and no colour is resolved. The raster half
/// — a BMP, a GIF or a TIFF — is decoded by <c>Rendlio.Ir</c>'s first-party decoders and re-encoded
/// by <see cref="PngEncoder"/> with stored deflate (RE-1253): §2.1's lossless re-encode, which earns
/// <b>W4101</b> and <c>F-IMG-transcode</c> <c>rendered</c>. Beside the two halves stands the SVG part an
/// anchored picture's <c>asvg:svgBlip</c> reaches (RE-1254), which FS-01 §2.1.1 translates to IR paths
/// in layer 7: it is copied out verbatim under the codec <c>svg</c>, with no bounds at all and without
/// being parsed (see <see cref="Pass.AdmitSvg"/>). A part outside those three was already
/// classified and reported by <see cref="MediaParts.Report"/> one stage earlier — a metafile
/// (<b>W4102</b>), a spelling this engine does not know (<b>W4103</b>) — and this pass adds no
/// second sentence about it. That boundary is the whole of the division of labour:
/// <see cref="MediaParts"/> says what a part <em>is</em>, from the package's own declaration and
/// without opening anything; this pass says whether its bytes are <em>usable</em>, and is the first
/// stage that opens one.</para>
/// <para><b>An SVG part no anchored picture embeds is reported here too, from §2.1's detection row</b>,
/// because §2.1.1's per-picture arm cannot reach it. <see cref="MediaParts.Report"/>
/// stays silent about an SVG part because layer 7's picture arm reports the picture that embeds it
/// — but layer 7 reaches anchored pictures only, so an SVG part that no anchored picture embeds (a
/// picture inside a group, which RE-1857 is still to draw, or a shape's picture fill) would
/// otherwise be lost in silence. This is the first stage that knows the frames and so the first that
/// can tell the two apart: such a part takes <b>W4104</b> and one <c>F-IMG-svg</c> <c>unsupported</c>
/// occurrence, named by its part name (<see cref="ReportUnreachedSvg"/>).</para>
/// <para><b>Why it is driven from the model rather than from the part graph.</b> Three of the things
/// this pass has to say name a sheet — FS-12 §11.1's per-sheet cap, §11.2's skipped image and §2.1's
/// byteless picture — and the part graph knows no sheet. It also has to know which parts are
/// <em>anchored</em>, and by a frame that prints, which is a fact about a frame; a media part the
/// drawing declares and no such <c>xdr:pic</c> embeds is bytes nothing would ever draw, and
/// admitting it would put a payload on the model that no consumer can reach.</para>
/// <para><b>Why it is not part of FS-01 §3.1's composed intake.</b> §3.1 publishes a
/// <em>report-free</em> form of the read for FS-13 §3 step 4's probe host, and that host
/// paginates: it needs sheet names, extents and print settings, and it needs no pixel at all.
/// Folding this pass into the intake would make every probe open — and now decode — every media
/// part of every workbook in a corpus sweep for bytes it then discards, and it would need a
/// <see cref="ReportBuilder"/> to do it, which is the one thing §3.1's second form does not have.
/// So the intake produces the model and <c>WorkbookLoading</c> calls this pass over it, which is
/// the same shape FS-11's two passes already have.</para>
/// <para><b>A part only frames that do not print embed is never opened.</b> FS-03 OPEN-50
/// implemented "a hidden frame covers no cell": Excel does not show it, it extends no printed
/// extent and nothing will paint it — and FS-03 §14.1 says the same of a frame whose
/// <c>clientData/@fPrintsWithSheet</c> is <c>0</c>. Opening such a part's bytes would be work no
/// output can consume, and every sentence this pass could write about them — a transcode, a
/// refusal, a guard, a dangling relationship — would be about content the page does not carry.
/// FS-01 §2.1 states the rule: a part reached only by frames that do not print affects no output and
/// owes no entry, because FS-00 §7's "silence is a defect" is about content that changes the output.
/// A part that <em>some</em> printing frame also anchors is opened for that frame, so hiding one of
/// two copies costs the other nothing. What a hidden picture does still cost is FS-12 §11.1's
/// count, which is charged in <see cref="DrawingReader"/> over every anchored picture regardless —
/// the cap is about what a hostile file declares, not about what a page shows.</para>
/// <para><b>A raster only pictures inside a group embed is reported, and is not opened.</b> This
/// pass opens parts for top-level frames alone: FS-12 §11 item 1's per-sheet tally counts anchored
/// pictures and not a group's members, and FS-12 OPEN-18 records that the tally and this pass's
/// decode set have to name one population. Layer 7 draws no picture a group holds either (RE-1857).
/// So a BMP, GIF or TIFF part that no printing top-level frame embeds and a member of a printing
/// group does — through any depth of nested groups, none of them hidden, and the member not hidden
/// itself — is a picture the page loses that no other stage reports since the graph stage's W4103
/// about rasters retired: it gets that W4103 and <c>F-IMG-transcode</c> <c>unsupported</c> here,
/// once per part and without being opened. That happens once every top-level frame of every sheet
/// has been decided, so a part a printing top-level frame anywhere also embeds has been decided for
/// that frame and its grouped copies add nothing. A grouped JPEG or PNG raises no codec question
/// and gets nothing here. FS-01 §2.1 states the rule beside the hidden-frame one.</para>
/// <para><b>Per part, not per frame — the opposite of the frame pass beside it.</b> Opening,
/// classifying, header-reading, the pixel cap and the transcode are all decisions about one part's
/// bytes, and two frames anchoring one logo share every one of them. So each part is decided once
/// and each sentence about bytes is raised once, at the first printing frame that reaches it, whose
/// sheet the guard's message names. FS-03 §14.1's layer-7 picture arm counts the opposite way, once
/// per frame: a part two frames anchor is two pictures on the page, drawn or lost twice. FS-01 §2.1
/// states both rules and this pass is the second one's other half.</para>
/// <para><b>What is registered with the governor.</b> A pass-through payload registers nothing: no
/// decode happens here, and what this pass holds is the encoded part, whose size the container walk
/// already charged against FS-12 §3.1's entry and total budgets when
/// <see cref="GuardedPackage.OpenPart(OpcPart)"/> inflated it — the back-end that eventually draws it
/// is where <see cref="ResourceGovernor.AddTrackedNativeBytes"/> is called for it. A transcode
/// <em>does</em> decode, so FS-12 §11 item 3 applies here: <see cref="TranscodeBytesPerPixel"/> bytes
/// a pixel are registered before the decoder runs and released once the PNG exists or the decoder
/// has refused, and the per-decode checkpoint FS-12 §6 item 4 owes is taken between the two. A
/// checkpoint is also taken per part, on the entry cadence: a workbook whose thousand media parts
/// are each half a gigabyte must be able to observe the deadline between them.</para>
/// <para><b>It records no <c>F-IMG-picture</c> occurrence.</b> Every anchored picture earns exactly
/// one, from layer 7's picture arm (<c>Rendlio.Layout.PictureFramePainter</c>, RE-1248), located at
/// its frame and written when the arm decides — and <see cref="ReportBuilder.Add"/> aggregates by
/// <c>(id, status)</c>, so a second entry here would count one picture twice. The arm reads this
/// pass's answer to decide: a key in <see cref="WorkbookModel.Media"/> is a picture it draws, and
/// no key is one it reports as <c>unsupported</c> in the words <see cref="DrawingFrame.Source"/>
/// selects. What this pass adds is about the bytes: W4106 for the byteless arm, a raster's
/// <c>F-IMG-transcode</c> with W4101 or W4103, and FS-12 §11.2's <c>F-SEC-image-guard</c> — a
/// different feature, about the guard rather than about the picture.</para>
/// </remarks>
public static class MediaNormalisation
{
    /// <summary>
    /// What one pixel of a transcode is registered against FS-12 §7 item 4's cap: the most bytes
    /// live at once anywhere on the route, per decoded pixel.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The peak is inside the re-encode, not the decode.</b> <see cref="PngEncoder.Encode"/> lays
    /// the samples out as filtered scanlines, allocates the PNG file, and builds the stored zlib
    /// stream while both are still referenced — three buffers of at most four bytes a pixel each —
    /// and the decoded colour and alpha planes it is reading from are four more. So sixteen, which
    /// is above every decoder's own peak: <see cref="BmpDecoder"/> holds its two planes,
    /// <see cref="GifDecoder"/> those and one index a frame pixel, and <see cref="TiffDecoder"/>
    /// those and its widest strip — eight bytes a pixel for a one-strip 16-bit RGBA page, so twelve.
    /// </para>
    /// <para>
    /// <b>Not the four FS-12 §7 item 4's first sentence writes</b>, which is a decoded raster's own
    /// size: FS-12 §11's table states the registration per route as that route's live peak, because
    /// item 2's cap is in pixels and item 3's registration is in bytes and the two are only as safe
    /// together as the conversion between them. That table carries this route's row. What survives
    /// the transcode is the PNG file alone, a third of the figure or less, and it lives on the model
    /// as the payload; the registration is released once it exists.
    /// </para>
    /// </remarks>
    internal const int TranscodeBytesPerPixel = 16;

    /// <summary>
    /// The two <see cref="MediaImage.Codec"/> tokens, which are <see cref="Rendlio.Ir.IrImage"/>'s
    /// two and are held to exactly that pair by <c>Rendlio.Ir.IrValidator</c>. Spelled here rather
    /// than taken from a constant because that assembly publishes none — the strings are literals
    /// there too — and <c>MediaNormalisationTests</c> holds these equal to the validator's from the
    /// side that sees both.
    /// </summary>
    private const string PngToken = "png";

    /// <inheritdoc cref="PngToken"/>
    private const string JpegToken = "jpeg";

    private const string GuardSkippedDetail =
        "The image's declared bounds are over RENDLIO_MAX_IMAGE_PIXELS, so it was not decoded and "
        + "nothing is drawn in its anchor rectangle (FS-12 §11.2). The bounds were read from the "
        + "codec header alone — no pixel of the image was decompressed — which is what makes the "
        + "guard cheaper than the decode it refuses. The conversion continues; whether a breach "
        + "should instead abort is FS-12 OPEN-3.";

    /// <summary>The <c>detail</c> of a transcode that carried the whole of its source.</summary>
    internal const string TranscodedDetail =
        "FS-01 §2.1: the raster was decoded by Rendlio Sheets' own decoder and re-encoded as a PNG "
        + "with stored deflate — a lossless re-encode, so its samples, and its transparency where it "
        + "has any, reach the page as the file states them.";

    /// <summary>
    /// The <c>detail</c> of a raster-declared part whose bytes carry no header the transcode reads.
    /// </summary>
    internal const string UnreadableDetail =
        "The package declares this part a BMP, GIF or TIFF and its bytes do not open with a "
        + "well-formed header of any of the three — a payload of some other format under that "
        + "declaration included — so its bounds could not be measured (FS-12 §11.2) and it was not "
        + "decoded. Nothing is drawn in its anchor rectangle (FS-01 §2.1).";

    /// <summary>
    /// The <c>detail</c> of a raster that only pictures inside a group embed, which this pass
    /// reports and does not open.
    /// </summary>
    internal const string GroupedDetail =
        "Every picture that embeds this raster and prints is inside a group (xdr:grpSp), and this "
        + "release draws no picture a group holds (RE-1857), so the raster was neither opened nor "
        + "decoded and nothing is drawn for it (FS-01 §2.1).";

    /// <summary>
    /// Runs FS-01 §2.1's media normalisation and FS-12 §11's pre-decode bounds guard and decode
    /// registration over a finished model.
    /// </summary>
    /// <param name="package">
    /// The container, still open. Media parts are read through it and through nothing else.
    /// </param>
    /// <param name="graph">The part graph, for each media part's declared content type.</param>
    /// <param name="governor">
    /// The run's governor: <c>RENDLIO_MAX_IMAGE_PIXELS</c> is read from its limits, a transcode's
    /// buffers are registered with it before they are allocated, and a checkpoint is taken on the
    /// entry cadence as parts are opened and after every transcode.
    /// </param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="workbook">The model, with each sheet's drawing part already read into it.</param>
    /// <returns>
    /// The same model with <see cref="WorkbookModel.Media"/> filled — every other member
    /// unchanged, and the input left untouched.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A media part's local header contradicts the central directory, or its entry does not decode
    /// (FS-12 §3.1 step 6): <c>invalid-input</c>, exit 3.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// A container budget was breached inflating a media part, a transcode's registration would pass
    /// the memory cap, or the run's deadline or memory cap was passed at a checkpoint (exit 4).
    /// <b>Not</b> the pixel cap, which skips the image and lets the conversion continue (FS-12
    /// §11.2).
    /// </exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    /// <remarks>
    /// Idempotent per model, not per call: the pipeline calls it once, and calling it twice for
    /// one model would double every warning it raises. The returned model is safe to call it on
    /// again only in the sense that the media table would come out equal — the report would not.
    /// </remarks>
    public static WorkbookModel Apply(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        WorkbookModel workbook)
    {
        ArgumentNullException.ThrowIfNull(governor);

        return ApplyWith(package, graph, governor, report, workbook, TranscodeSeams.For(governor));
    }

    /// <summary>
    /// <see cref="Apply(GuardedPackage, OpcPartGraph, ResourceGovernor, ReportBuilder, WorkbookModel)"/>
    /// over a given set of <see cref="TranscodeSeams"/> — the conversion's own, or a test's.
    /// </summary>
    /// <param name="package">The container, still open.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor, for its limits and its checkpoints.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="workbook">The model.</param>
    /// <param name="seams">The registration and the three decoders a transcode calls.</param>
    /// <returns>The model with its media table filled.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static WorkbookModel ApplyWith(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        WorkbookModel workbook,
        TranscodeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(seams);

        var pass = new Pass(package, graph, governor, report, seams);

        // Every part an anchored picture names, through either of its two relationships and whether
        // the picture prints or not: the parts layer 7's picture arm speaks for. ReportUnreachedSvg
        // speaks for the SVG parts outside this set, and for no others.
        var anchored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Sheet sheet in workbook.Sheets)
        {
            foreach (DrawingFrame frame in sheet.Drawings)
            {
                if (frame.Kind != DrawingFrameKind.Picture)
                {
                    continue;
                }

                if (frame.ImagePartName is { } blip)
                {
                    anchored.Add(blip);
                }

                if (frame.SvgPartName is { } vector)
                {
                    anchored.Add(vector);
                }

                // A frame that does not print is not this pass's, whatever its bytes are: layer 7
                // grades it `skipped` before it asks about them, and nothing here may speak for
                // content no page carries — the rule in this type's remarks, and FS-01 §2.1's.
                if (frame.Hidden || !frame.PrintsWithSheet)
                {
                    continue;
                }

                // FS-01 §2.1.1's second payload, ahead of the first: a picture whose SVG the package
                // holds is drawn from it when the translator carries it, and the PNG below is its
                // fallback. Opened here for the same reason the PNG is — this is the pass that turns
                // a frame's relationships into bytes — and decided per part like it.
                if (frame.SvgSource == PictureSource.Embedded && frame.SvgPartName is { } svgPart)
                {
                    pass.AdmitSvg(svgPart);
                }

                switch (frame.Source)
                {
                    case PictureSource.Dangling when frame.SvgSource == PictureSource.Embedded:
                        // The PNG blip promises a part the package does not hold, but the picture
                        // is an SVG picture whose SVG the package does hold — and FS-01 §2.1.1 is
                        // what it is reported under. Its blip is the fallback FS-01 §2.1.1 reaches
                        // for only when the SVG is not carried, and "a picture whose a:blip is
                        // missing" is a case §2.1.1 words itself: if the translator carries the SVG,
                        // the picture is drawn and W4106's "not rendered" would be false; if it does
                        // not, layer 7 raises W4104 for the picture. Either way the sentence is the
                        // picture arm's, and one W41xx here as well would be a second about one
                        // picture.
                        break;

                    case PictureSource.Dangling:
                        // RE-220's silence, closed. The frame earns an F-IMG-picture occurrence from
                        // layer 7's picture arm whose detail says the package holds no bytes for it;
                        // what was missing was a code a reader can filter on, because "this
                        // picture's payload is not one layer 7 draws" and "this file promises a
                        // picture it does not contain" are different sentences, and since layer 7
                        // paints pictures (RE-1248) a third — "drawn" — sits beside them.
                        report.Warn(
                            ParseWarnings.PictureBytesMissing,
                            WarningSeverity.Warn,
                            [],
                            DrawingFrames.Locate(sheet, frame));
                        break;

                    case PictureSource.Embedded when frame.ImagePartName is { } partName:
                        pass.Admit(sheet, frame, partName);
                        break;

                    case PictureSource.Linked:
                    case PictureSource.None:
                    case PictureSource.Embedded:
                    default:
                        // A LINKED picture's bytes are outside the package and this engine opens no
                        // path the input did not carry, so there is nothing to admit and nothing a
                        // later milestone will change; a picture with NO a:blip states no bytes at
                        // all. Both are already reported as themselves — layer 7's picture arm gives
                        // each its own F-IMG-picture wording off this same Source — and FS-00 §15
                        // rule 2 forbids minting a warning code for a construct FS-01 §2.1's table
                        // does not name one for. The `Embedded` arm below the `when` is unreachable:
                        // DrawingReader sets that value only with a resolved part name, and
                        // Rendlio.Model.PictureSource records the invariant.
                        break;
                }
            }
        }

        // FS-01 §2.1's grouped-raster rule, and only once every top-level frame of every sheet has
        // been decided: a part that a printing top-level frame anywhere in the workbook also embeds
        // has been transcoded, refused or skipped for that frame by now, and a grouped copy of it
        // adds nothing. What is left is a raster only pictures inside a group embed. Layer 7 draws
        // no such picture (RE-1857), so this pass does not open it; it reports it instead, because
        // since RE-1253 no other stage does. A group that does not print is passed over whole, for
        // the reason a top-level frame that does not print is.
        foreach (Sheet sheet in workbook.Sheets)
        {
            foreach (DrawingFrame frame in sheet.Drawings)
            {
                if (frame.Content is GroupContent group && !frame.Hidden && frame.PrintsWithSheet)
                {
                    pass.Grouped(group);
                }
            }
        }

        ReportUnreachedSvg(graph, report, anchored);

        return workbook with { Media = pass.Media };
    }

    /// <summary>
    /// §2.1's SVG detection row, for the SVG parts §2.1.1's per-picture arm cannot reach: one
    /// <b>W4104</b> and one <c>F-IMG-svg</c> <c>unsupported</c> occurrence per such part.
    /// </summary>
    /// <param name="graph">The part graph.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="anchored">Every part an anchored picture names, through either relationship.</param>
    /// <remarks>
    /// <para>
    /// <b>Which parts.</b> Every part <see cref="MediaParts.FromDrawings"/> lists that
    /// <see cref="MediaParts.Classify"/> calls an SVG and that no anchored picture names. A part an
    /// anchored picture does name is that picture's to report, from layer 7 — drawn, approximated,
    /// skipped or not drawn — and a hidden picture is still such a picture. What is left is a part
    /// reached only from somewhere layer 7 does not draw a picture from: a picture inside an
    /// <c>xdr:grpSp</c> (RE-1857) or a shape's <c>a:blipFill</c> (FS-19 §4, RE-1858). Both draw
    /// nothing for the SVG, so the honest grade is <c>unsupported</c>.
    /// </para>
    /// <para>
    /// <b>Per part, named by the part.</b> The frames that reach such a part are not on any list this
    /// pass walks — a grouped picture is a member of its group's frame — so there is no picture name
    /// to give, and FS-01 §2.1's detection rows name a part for exactly that reason. A part two
    /// grouped pictures share is one sentence, which is the per-part rule those rows state.
    /// </para>
    /// </remarks>
    private static void ReportUnreachedSvg(OpcPartGraph graph, ReportBuilder report, HashSet<string> anchored)
    {
        foreach (string partName in MediaParts.FromDrawings(graph))
        {
            if (anchored.Contains(partName)
                || MediaParts.Classify(graph.ContentTypes.For(partName), partName).Format != MediaFormat.Svg)
            {
                continue;
            }

            var where = ReportLocation.ForObject(null, partName);
            report.Warn(ParseWarnings.SvgNotRendered, WarningSeverity.Warn, [partName], where);
            report.Add(Features.F_IMG_Svg, FeatureStatus.Unsupported, where, MediaParts.SvgNotDrawnDetail);
        }
    }

    /// <summary>
    /// The <c>detail</c> of a raster whose decoder refused it: what was decided, then the decoder's
    /// own sentence, which names the structure it refused and the value the file stated there.
    /// </summary>
    /// <param name="refusal">The refusal's message.</param>
    /// <returns>The detail.</returns>
    /// <remarks>
    /// <b>Varies with the part, deliberately.</b> FS-01 §2.1 makes the refusal's reason this
    /// occurrence's detail — "a reason a reader can act on" — and FS-09 §6 keeps the first non-null
    /// detail per aggregate, so a report over two refused rasters names the first one's construct
    /// and its occurrence list names both parts. <c>CellContentLayout.DictionaryScriptDetail</c>
    /// makes the same trade for the same reason. The decoders' sentences quote header fields and
    /// counts — the markup tokens FS-09 §5 admits — and never a byte of a pixel.
    /// </remarks>
    internal static string RefusedDetail(string refusal) =>
        "The raster's decoder refused it, so it was not decoded and nothing is drawn in its anchor "
        + "rectangle (FS-01 §2.1): " + refusal;

    /// <summary>
    /// The <c>detail</c> of a raster that decoded to bounds its header does not state, which neither
    /// FS-12 §11.2's guard nor the registration was about.
    /// </summary>
    /// <param name="decoded">The decoded raster.</param>
    /// <param name="header">What the header said.</param>
    /// <returns>The detail.</returns>
    internal static string BoundsDisagreeDetail(DecodedImage decoded, ImageHeader header) => string.Format(
        CultureInfo.InvariantCulture,
        "The raster decoded to {0} x {1} and its header states {2} x {3}, so the bounds FS-12 "
            + "§11.2's guard measured and the decode was registered for are not the image's. It is "
            + "not admitted, and nothing is drawn in its anchor rectangle (FS-01 §2.1).",
        decoded.Width,
        decoded.Height,
        header.Width,
        header.Height);

    /// <summary>The <c>detail</c> of a raster that decoded and whose PNG re-encode was refused.</summary>
    /// <param name="refusal">The encoder's message.</param>
    /// <returns>The detail.</returns>
    internal static string EncodeRefusedDetail(string refusal) =>
        "The raster decoded and its re-encode as a PNG was refused, so it is not admitted and "
        + "nothing is drawn in its anchor rectangle (FS-01 §2.1): " + refusal;

    /// <summary>
    /// The <c>detail</c> of a transcode that drew less than its whole source: which of FS-01 §2.1's
    /// multi-image readings applied, each with the count that makes it one.
    /// </summary>
    /// <param name="frames">A GIF's image-descriptor count, or 1 for any other format.</param>
    /// <param name="frameSmallerThanScreen">Whether a GIF's first frame left part of its screen uncovered.</param>
    /// <param name="pages">A TIFF's IFD count, or 1 for any other format.</param>
    /// <returns>The detail, or <see langword="null"/> when none applied and the transcode is whole.</returns>
    internal static string? ApproximatedDetail(int frames, bool frameSmallerThanScreen, int pages)
    {
        var clauses = new List<string>();

        if (frames > 1)
        {
            clauses.Add(string.Format(
                CultureInfo.InvariantCulture,
                "an animated GIF of {0} frames — its first frame is drawn and the other {1} are "
                    + "dropped, which is what Excel's PDF export prints for one (FS-01 §2.1)",
                frames,
                frames - 1));
        }

        if (frameSmallerThanScreen)
        {
            clauses.Add(
                "a GIF whose first frame does not cover its logical screen — what the frame leaves "
                + "uncovered is drawn transparent, and what Excel prints there is unmeasured (FS-01 "
                + "OPEN-46)");
        }

        if (pages > 1)
        {
            clauses.Add(string.Format(
                CultureInfo.InvariantCulture,
                "a TIFF of {0} pages — its first page is drawn and the other {1} are dropped, and "
                    + "which page Excel prints is unmeasured (FS-01 OPEN-47)",
                pages,
                pages - 1));
        }

        return clauses.Count == 0
            ? null
            : "The raster was decoded and re-encoded as a PNG, and not all of it reaches the page: "
                + string.Join("; ", clauses) + ".";
    }

    /// <summary>The token <b>W4101</b> names what a raster was transcoded from by.</summary>
    /// <param name="codec">A transcode format.</param>
    /// <returns><c>bmp</c>, <c>gif</c> or <c>tiff</c> — <see cref="MediaParts.Classify"/>'s own spellings.</returns>
    private static string TokenOf(ImageCodec codec) => codec switch
    {
        ImageCodec.Bmp => "bmp",
        ImageCodec.Gif => "gif",
        _ => "tiff",
    };

    /// <summary>One run of the pass: its context, the media table it fills, and what it has decided.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="seams">The registration and the decoders a transcode calls.</param>
    private sealed class Pass(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        TranscodeSeams seams)
    {
        /// <summary>
        /// Every part this pass has already ruled on — admitted or not. Both halves matter: the
        /// admitted ones are in <see cref="Media"/>, and the refused ones must not be opened,
        /// header-read, decoded or reported a second time because a second frame, or a group's
        /// member, embeds them.
        /// </summary>
        private readonly HashSet<string> _decided = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The same ledger for the SVG arm, kept apart because the two arms ask different questions
        /// of one part: a part one frame's <c>a:blip</c> names and another frame's
        /// <c>asvg:svgBlip</c> names is refused by the first arm and admitted by the second,
        /// whichever frame comes first.
        /// </summary>
        private readonly HashSet<string> _decidedSvg = new(StringComparer.OrdinalIgnoreCase);

        private readonly CheckpointCounter _checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        /// <summary>
        /// The media table, keyed by the comparer <see cref="WorkbookModel.Media"/> documents, named
        /// from the side that can see both: OPC part names compare ASCII-case-insensitively, which
        /// is what OpcPartName.Comparer does for the container walk and the part graph, and what a
        /// model living below Rendlio.Ooxml has to spell for itself.
        /// </summary>
        internal Dictionary<string, MediaImage> Media { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Decides one part, at the first printing frame that reaches it.</summary>
        /// <param name="sheet">The sheet the frame is anchored on.</param>
        /// <param name="frame">The frame.</param>
        /// <param name="partName">The part its <c>a:blip/@r:embed</c> resolved to.</param>
        internal void Admit(Sheet sheet, DrawingFrame frame, string partName)
        {
            if (!_decided.Add(partName))
            {
                return;
            }

            // Classified before it is opened, by the package's own declaration, exactly as
            // MediaParts.Report classifies it — the same call, so the two stages can never disagree
            // about what a part is. A metafile and an unrecognised format leave here silently: that
            // stage has already given each W4102 or W4103 and an F-IMG-* occurrence, and §2.1's
            // boundary rules are about not saying one thing twice.
            (MediaFormat format, string codec) = MediaParts.Classify(graph.ContentTypes.For(partName), partName);
            if (format is not (MediaFormat.PassThrough or MediaFormat.Raster)
                || !package.TryGetPart(partName, out OpcPart? part))
            {
                return;
            }

            _checkpoints.Advance();

            byte[] bytes;
            using (MemoryStream content = package.OpenPart(part))
            {
                bytes = content.ToArray();
            }

            var where = ReportLocation.ForObject(null, partName);
            bool readable = ImageHeader.TryRead(bytes, out ImageHeader header);

            // The header decides the decoder, but only inside the arm the declaration chose: a part
            // declared one pass-through codec whose bytes are the other is still a pass-through
            // payload (OPEN-43 (d)), and a raster declared as one of the three whose bytes are
            // another of the three is still a raster — what the header cannot do is move a part
            // between arms, because §2.1's "declared format, never sniffed bytes" decides the arm.
            if (format == MediaFormat.PassThrough)
            {
                if (!readable || header.Codec is not (ImageCodec.Png or ImageCodec.Jpeg))
                {
                    // The package declares a JPEG or a PNG and the bytes are neither — truncated,
                    // padded, or some third format under a borrowed content type. W4103's sentence
                    // is "Image '{0}' ({1}) not rendered", which is true and is the code §2.1's
                    // table already gives to a payload the IR cannot take; the codec token is what
                    // the package claimed, because that is the fact the file states and the one a
                    // reader has to reconcile. No new code for it: FS-00 §15 rule 2, and the row
                    // this lands in is the table's own last one. A BMP, GIF or TIFF under a
                    // pass-through declaration lands here too, as it did before the header reader
                    // knew those three.
                    report.Warn(ParseWarnings.MediaNotRendered, WarningSeverity.Warn, [partName, codec], where);
                    return;
                }

                if (WithinCap(sheet, frame, partName, header))
                {
                    AdmitVerbatim(partName, bytes, header);
                }

                return;
            }

            if (!readable || header.Codec is not (ImageCodec.Bmp or ImageCodec.Gif or ImageCodec.Tiff))
            {
                Refuse(partName, codec, where, UnreadableDetail);
                return;
            }

            if (WithinCap(sheet, frame, partName, header))
            {
                Transcode(partName, codec, bytes, header, where);
            }
        }

        /// <summary>
        /// FS-01 §2.1.1's second payload: the SVG part an anchored picture's <c>asvg:svgBlip</c>
        /// resolved to, admitted under the codec <c>svg</c> when the package declares it an SVG.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>No bounds, and that is not an omission.</b> <see cref="MediaImage.Width"/> and
        /// <see cref="MediaImage.Height"/> are a raster's pixel extent, read from its header so FS-12
        /// §11.2's pixel cap can be checked before a decode; an SVG has no pixels and is never decoded.
        /// Its geometry is the translator's — <c>viewBox</c> onto the anchor rectangle, FS-01 §2.1.1 —
        /// and its costs are bounded by the translator's own four caps and by <c>GuardedXml</c>'s, which
        /// read the part when layer 7 translates it. So both are 0 and the payload claims no alpha.
        /// </para>
        /// <para>
        /// <b>Declared format, as for every part here.</b> A target the package does not declare an SVG
        /// — a content type and an extension <see cref="MediaParts.Classify"/> puts in another arm — is
        /// not admitted: an <c>asvg:svgBlip</c> pointing at a PNG is not an SVG picture's SVG, and the
        /// picture arm then draws the picture's own blip, reporting why. Nothing is parsed here either;
        /// a part that is not well-formed XML is the translator's to refuse, as content, when it reads it.
        /// </para>
        /// </remarks>
        /// <param name="partName">The part.</param>
        internal void AdmitSvg(string partName)
        {
            if (!_decidedSvg.Add(partName))
            {
                return;
            }

            (MediaFormat format, _) = MediaParts.Classify(graph.ContentTypes.For(partName), partName);
            if (format != MediaFormat.Svg || !package.TryGetPart(partName, out OpcPart? part))
            {
                return;
            }

            _checkpoints.Advance();

            byte[] bytes;
            using (MemoryStream content = package.OpenPart(part))
            {
                bytes = content.ToArray();
            }

            // TryAdd rather than Add: a part some other frame's a:blip names is refused by the
            // pass-through arm and never reaches the table under that name, so a collision is not
            // reachable today — but the two arms keep separate ledgers, and the first payload a part
            // was admitted as is the one it keeps.
            Media.TryAdd(partName, new MediaImage(partName, MediaParts.SvgCodec, bytes, 0, 0, false));
        }

        /// <summary>
        /// Walks one printing group's members for the parts FS-01 §2.1's grouped-raster rule is
        /// about: recursively, through every nested group that is not hidden, and past every member
        /// that is.
        /// </summary>
        /// <param name="group">The group.</param>
        /// <remarks>
        /// The depth is what the model can hold: <see cref="DrawingReader"/> builds a nested group
        /// by the same recursion, under FS-12 §4's element-depth cap.
        /// </remarks>
        internal void Grouped(GroupContent group)
        {
            foreach (GroupMember member in group.Members)
            {
                // FS-19 §3's closing rule: a hidden member is not drawn, and a hidden nested group
                // draws none of its members, so neither is content a page carries.
                if (member.Hidden)
                {
                    continue;
                }

                if (member.Content is GroupContent nested)
                {
                    Grouped(nested);
                }
                else if (member is { Kind: DrawingFrameKind.Picture, Source: PictureSource.Embedded, ImagePartName: { } partName })
                {
                    Unopened(partName);
                }
            }
        }

        /// <summary>
        /// A part only pictures inside a group embed: <b>W4103</b> and <c>F-IMG-transcode</c>
        /// <c>unsupported</c> when it is a raster, and nothing when it is not. The part is not
        /// opened either way.
        /// </summary>
        /// <param name="partName">The part a member's <c>a:blip/@r:embed</c> resolved to.</param>
        private void Unopened(string partName)
        {
            if (!_decided.Add(partName))
            {
                return;
            }

            // The graph stage has already reported a metafile or an unrecognised format from its
            // declaration, and a JPEG or a PNG raises no codec question: what its member earns is
            // layer 7's to say (RE-1857). Only a raster has no other stage to speak for it — the
            // graph stage's W4103 about it retired with RE-1253 — and the sentence is the one a
            // raster got before the codec existed, because nothing draws it now either.
            (MediaFormat format, string codec) = MediaParts.Classify(graph.ContentTypes.For(partName), partName);
            if (format == MediaFormat.Raster)
            {
                Refuse(partName, codec, ReportLocation.ForObject(null, partName), GroupedDetail);
            }
        }

        /// <summary>
        /// FS-12 §11.2, before any decode: whether the header's bounds are inside
        /// <c>RENDLIO_MAX_IMAGE_PIXELS</c>, and the guard's two entries when they are not.
        /// </summary>
        /// <param name="sheet">The sheet the first printing frame is on, which W8106 names.</param>
        /// <param name="frame">That frame, which the guard's entries are located at.</param>
        /// <param name="partName">The part.</param>
        /// <param name="header">What its header said.</param>
        /// <returns>Whether the image may be decoded — or, for a pass-through, admitted.</returns>
        private bool WithinCap(Sheet sheet, DrawingFrame frame, string partName, ImageHeader header)
        {
            // The multiplication is `checked` in a long because the header admits two int
            // dimensions whose product overflows int by a factor of billions, and an overflow that
            // wrapped to a small positive number would walk straight through the guard this line IS.
            long pixels = checked((long)header.Width * header.Height);
            if (pixels <= governor.Limits.MaxImagePixels)
            {
                return true;
            }

            ReportLocation where = DrawingFrames.Locate(sheet, frame);

            report.Warn(
                SecurityWarnings.ImagePixelsExceeded,
                WarningSeverity.Warn,
                [partName, sheet.Name, header.Width, header.Height, governor.Limits.MaxImagePixels],
                where);
            report.Add(Features.F_SEC_ImageGuard, FeatureStatus.Skipped, where, GuardSkippedDetail);
            return false;
        }

        /// <summary>§2.1's pass-through half: the part's bytes onto the model, unchanged.</summary>
        /// <param name="partName">The part.</param>
        /// <param name="bytes">Its bytes.</param>
        /// <param name="header">What its header said — a PNG's or a JPEG's.</param>
        private void AdmitVerbatim(string partName, byte[] bytes, ImageHeader header)
        {
            // The token is the HEADER's, not the declaration's — the one place in this pass where the
            // bytes outrank what the package said, and only because the question has changed. §2.1's
            // "declared format, never sniffed bytes" decides which ARM a part falls in, and that
            // decision is already made: the part is pass-through, so it will be opened rather than
            // refused. What token to write on the payload is a different question, and writing "png"
            // on a JFIF stream because the content type said so would hand a back-end a decoder that
            // cannot read it. Both values are admissible payloads, so a file that mislabels one
            // pass-through codec as the other still renders; FS-01 OPEN-43 records that the section
            // states no rule for the disagreement and that this is what was implemented.
            //
            // What is deliberately NOT recorded here is EXIF orientation, and the bytes go onto the
            // model exactly as written either way. RE-1241 measured both halves of what that leaves:
            // a picture Excel inserted carries its orientation as a:xfrm/@rot, which is FS-03 §14.1's
            // rotation and layer 7's picture arm reports it there; a picture another producer wrote with
            // raw EXIF and no @rot is FS-01 OPEN-42, whose implemented fallback is that nothing reads
            // the tag and the picture draws unrotated. PNG's gAMA/iCCP/sRGB chunks were measured too and
            // change nothing Excel draws, so FS-01 §2.1 gives them no entry at all.
            Media.Add(
                partName,
                new MediaImage(
                    partName,
                    header.Codec == ImageCodec.Png ? PngToken : JpegToken,
                    bytes,
                    header.Width,
                    header.Height,
                    header.HasAlpha));
        }

        /// <summary>
        /// §2.1's raster half: decode, re-encode as PNG, admit, and say so — or refuse, and say why.
        /// </summary>
        /// <param name="partName">The part.</param>
        /// <param name="codec">The token the package declared it as, which a refusal's W4103 names.</param>
        /// <param name="bytes">Its bytes.</param>
        /// <param name="header">What its header said — a BMP's, a GIF's or a TIFF's, inside the cap.</param>
        /// <param name="where">The part-name location every entry about its bytes carries.</param>
        private void Transcode(string partName, string codec, byte[] bytes, ImageHeader header, ReportLocation where)
        {
            long maxPixels = governor.Limits.MaxImagePixels;

            // FS-12 §11 item 3: registered before the decoder allocates a byte, which is what lets
            // the memory cap refuse a transcode it cannot absorb rather than discover it afterwards.
            // A refusal is a ResourceLimitException (W8110, exit 4) and travels on: the run ends, and
            // nothing was registered for the finally below to release. Saturating, because the guard
            // admits whatever pixel count an operator's cap allows and only the decoders' own
            // ceilings bound it further — a product that wrapped would register a release.
            long pixels = (long)header.Width * header.Height;
            long registered = pixels > long.MaxValue / TranscodeBytesPerPixel
                ? long.MaxValue
                : pixels * TranscodeBytesPerPixel;
            seams.TrackNativeBytes(registered);

            try
            {
                DecodedImage image;
                int frames = 1;
                bool frameSmaller = false;
                int pages = 1;

                try
                {
                    switch (header.Codec)
                    {
                        case ImageCodec.Bmp:
                            image = seams.DecodeBmp(bytes, maxPixels);
                            break;

                        case ImageCodec.Gif:
                            GifDecodeResult gif = seams.DecodeGif(bytes, maxPixels);
                            (image, frames, frameSmaller) = (gif.Image, gif.FrameCount, gif.FrameSmallerThanScreen);
                            break;

                        default:
                            TiffDecodeResult tiff = seams.DecodeTiff(bytes, maxPixels);
                            (image, pages) = (tiff.Image, tiff.PageCount);
                            break;
                    }
                }
                catch (InvalidDataException refusal)
                {
                    // The decoders' one refusal type: a compression, a photometric, a header version
                    // or a bit depth outside the baseline each implements, or a structure that does
                    // not hold together. The bytes are content, not an engine defect (FS-00 §10), so
                    // the run goes on without the picture and the report says why — which is what a
                    // raster got before the codec existed, now with a reason a reader can act on.
                    Refuse(partName, codec, where, RefusedDetail(refusal.Message));
                    return;
                }

                // The guard measured the header's bounds, and the registration above was sized from
                // them. A raster that decoded to other bounds is one neither was about, so it is not
                // admitted: every decoder here derives its raster from the fields the header reader
                // reads, and this is the line that keeps that true rather than assumed.
                if (image.Width != header.Width || image.Height != header.Height)
                {
                    Refuse(partName, codec, where, BoundsDisagreeDetail(image, header));
                    return;
                }

                byte[] png;
                try
                {
                    png = PngEncoder.Encode(image);
                }
                catch (ArgumentException refusal)
                {
                    // A decoded raster is always the shape the encoder takes, so the one way here
                    // is size: past about half a gigapixel with transparency the scanlines no longer
                    // fit in one array. An operator's raised pixel cap reaches it and the default
                    // does not — and either way it is a picture this run cannot carry, not a crash.
                    Refuse(partName, codec, where, EncodeRefusedDetail(refusal.Message));
                    return;
                }

                Media.Add(
                    partName,
                    new MediaImage(partName, PngToken, png, image.Width, image.Height, image.Alpha is not null));

                // One sentence per part, each in the source format's own token: W4101's {codec} is
                // what was transcoded, which is the header's — the claim is about work done.
                report.Warn(
                    ParseWarnings.ImageTranscoded,
                    WarningSeverity.Info,
                    [partName, TokenOf(header.Codec)],
                    where);

                string? approximated = ApproximatedDetail(frames, frameSmaller, pages);
                report.Add(
                    Features.F_IMG_Transcode,
                    approximated is null ? FeatureStatus.Rendered : FeatureStatus.Approximated,
                    where,
                    approximated ?? TranscodedDetail);

                // FS-12 §6 item 4's per-decode checkpoint, at the site that knows the decode
                // finished — and inside the registration, so a memory check sees the peak it was
                // registered for rather than the moment after it was released.
                governor.Checkpoint(PipelineStage.Parse);
            }
            finally
            {
                seams.TrackNativeBytes(-registered);
            }
        }

        /// <summary>A raster this pass does not admit: <b>W4103</b> and <c>F-IMG-transcode</c> <c>unsupported</c>.</summary>
        /// <param name="partName">The part.</param>
        /// <param name="codec">The token the package declared it as.</param>
        /// <param name="where">The part-name location.</param>
        /// <param name="detail">Why.</param>
        private void Refuse(string partName, string codec, ReportLocation where, string detail)
        {
            report.Warn(ParseWarnings.MediaNotRendered, WarningSeverity.Warn, [partName, codec], where);
            report.Add(Features.F_IMG_Transcode, FeatureStatus.Unsupported, where, detail);
        }
    }
}
