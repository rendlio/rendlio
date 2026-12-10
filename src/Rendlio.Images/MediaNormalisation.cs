using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images;

/// <summary>
/// FS-01 §2.1's images module: the pass that turns a workbook's anchored pictures into the media
/// table <see cref="WorkbookModel.Media"/> carries, under FS-12 §11's two image guards.
/// </summary>
/// <remarks>
/// <para><b>What it admits.</b> §2.1's pass-through half and nothing else — a JPEG or a PNG, the
/// two payloads FS-08 §3's IR takes verbatim — reached from a <c>drawing</c> part through an
/// anchored <c>xdr:pic</c>. The bytes are copied out of the container unchanged; no pixel is
/// decoded, nothing is re-encoded and no colour is resolved. A part outside that half was already
/// classified and reported by <see cref="MediaParts.Report"/> one stage earlier — a raster needing
/// transcode (<b>W4103</b>), a metafile (<b>W4102</b>), a spelling this engine does not know — and
/// this pass adds no second sentence about it. That boundary is the whole of the division of
/// labour: <see cref="MediaParts"/> says what a part <em>is</em>, from the package's own
/// declaration and without opening anything; this pass says whether its bytes are
/// <em>usable</em>, and is the first stage that opens one.</para>
/// <para><b>Why it is driven from the model rather than from the part graph.</b> Three of the four
/// things this pass has to say name a sheet — FS-12 §11.1's per-sheet cap, §11.2's skipped image
/// and §2.1's byteless picture — and the part graph knows no sheet. It also has to know which
/// parts are <em>anchored</em>, which is a fact about a frame; a media part the drawing declares
/// and no <c>xdr:pic</c> embeds is bytes nothing would ever draw, and admitting it would put a
/// payload on the model that no consumer can reach.</para>
/// <para><b>Why it is not part of FS-01 §3.1's composed intake.</b> §3.1 publishes a
/// <em>report-free</em> form of the read for FS-13 §3 step 4's probe host, and that host
/// paginates: it needs sheet names, extents and print settings, and it needs no pixel at all.
/// Folding this pass into the intake would make every probe open every media part of every
/// workbook in a corpus sweep for bytes it then discards — and it would need a
/// <see cref="ReportBuilder"/> to do it, which is the one thing §3.1's second form does not have.
/// So the intake produces the model and <c>WorkbookLoading</c> calls this pass over it, which is
/// the same shape FS-11's two passes already have.</para>
/// <para><b>A hidden frame's part is never opened.</b> FS-03 <b>OPEN-50</b> implemented "a hidden
/// frame covers no cell": Excel does not show it, it extends no printed extent and nothing will
/// paint it, so opening its bytes would be work no output can consume — and reporting its dangling
/// relationship would be a fidelity loss the page does not suffer. A part that <em>some</em>
/// visible frame also anchors is opened for that frame, so hiding one of two copies costs the
/// other nothing. What a hidden picture does still cost is FS-12 §11.1's count, which is charged
/// in <see cref="DrawingReader"/> over every anchored picture regardless — the cap is about what a
/// hostile file declares, not about what a page shows.</para>
/// <para><b>Per part, not per frame — the opposite of the frame pass beside it.</b> Opening,
/// classifying, header-reading and the pixel cap are all decisions about one part's bytes, and two
/// frames anchoring one logo share every one of them. So each part is decided once and each
/// warning about bytes is raised once, at the first non-hidden frame that reaches it, whose sheet
/// the message names. <see cref="DrawingFrames"/> counts the opposite way and says why: a picture
/// the page loses twice is two losses. FS-01 §2.1 states both rules and this pass is the second
/// one's other half.</para>
/// <para><b>Nothing is registered with the governor.</b> FS-12 §11 item 3 registers
/// <em>decoded</em> pixel buffers — <c>Width × Height × 4</c> — before allocating them, and no
/// decode happens here: what this pass holds is the encoded part, whose size the container walk
/// already charged against FS-12 §3.1's entry and total budgets when
/// <see cref="GuardedPackage.OpenPart(OpcPart)"/> inflated it. The back-end that eventually draws
/// a <see cref="MediaImage"/> is where <see cref="ResourceGovernor.AddTrackedNativeBytes"/>
/// belongs, and <see cref="MediaImage.Width"/> × <see cref="MediaImage.Height"/> is the product it
/// will register. A checkpoint <em>is</em> taken per part, on the entry cadence: a workbook whose
/// thousand media parts are each half a gigabyte must be able to observe the deadline between
/// them.</para>
/// <para><b>It records no <c>F-IMG-picture</c> occurrence.</b> Every anchored picture already
/// earns exactly one, from <see cref="DrawingFrames.Report"/>, located at its frame — and
/// <see cref="ReportBuilder.Add"/> aggregates by <c>(id, status)</c>, so a second
/// <c>unsupported</c> entry here would count one picture twice. What the frame pass cannot say is
/// <em>why</em> a particular picture has no bytes, and it does not have to: the frame carries
/// <see cref="DrawingFrame.Source"/>, so the wording it chooses is already the right one. What
/// this pass adds is the warning code FS-01 §2.1 owes the two byteless arms, and FS-12 §11.2's
/// <c>F-SEC-image-guard</c> — a different feature, about the guard rather than about the
/// picture.</para>
/// </remarks>
public static class MediaNormalisation
{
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

    /// <summary>
    /// Runs FS-01 §2.1's media normalisation and FS-12 §11.2's pre-decode bounds guard over a
    /// finished model.
    /// </summary>
    /// <param name="package">
    /// The container, still open. Media parts are read through it and through nothing else.
    /// </param>
    /// <param name="graph">The part graph, for each media part's declared content type.</param>
    /// <param name="governor">
    /// The run's governor: <c>RENDLIO_MAX_IMAGE_PIXELS</c> is read from its limits, and a
    /// checkpoint is taken on the entry cadence as parts are opened.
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
    /// A container budget was breached inflating a media part, or the run's deadline or memory cap
    /// was passed at a checkpoint (exit 4). <b>Not</b> the pixel cap, which skips the image and
    /// lets the conversion continue (FS-12 §11.2).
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
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(workbook);

        // The comparer WorkbookModel.Media documents, named from the side that can see both: OPC
        // part names compare ASCII-case-insensitively, which is what OpcPartName.Comparer does for
        // the container walk and the part graph, and what a model living below Rendlio.Ooxml has
        // to spell for itself.
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);

        // Every part this pass has already ruled on — admitted or not. Both halves matter: the
        // admitted ones are in `media`, and the refused ones must not be opened, header-read or
        // warned about a second time because a second frame anchors them.
        var decided = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        foreach (Sheet sheet in workbook.Sheets)
        {
            foreach (DrawingFrame frame in sheet.Drawings)
            {
                if (frame.Kind != DrawingFrameKind.Picture || frame.Hidden)
                {
                    continue;
                }

                switch (frame.Source)
                {
                    case PictureSource.Dangling:
                        // RE-220's silence, closed. The frame already carries an F-IMG-picture
                        // occurrence whose detail says the package holds no bytes for it; what was
                        // missing was a code a reader can filter on, because "a picture is not
                        // drawn at this milestone" and "this file promises a picture it does not
                        // contain" are the same sentence today and will not be once layer 7 paints a
                        // picture (RE-1161); the shape kinds it draws already are a third case.
                        report.Warn(
                            ParseWarnings.PictureBytesMissing,
                            WarningSeverity.Warn,
                            [],
                            DrawingFrames.Locate(sheet, frame));
                        break;

                    case PictureSource.Embedded when frame.ImagePartName is { } partName:
                        Admit(package, graph, governor, report, sheet, frame, partName, media, decided, checkpoints);
                        break;

                    case PictureSource.Linked:
                    case PictureSource.None:
                    case PictureSource.Embedded:
                    default:
                        // A LINKED picture's bytes are outside the package and this engine opens no
                        // path the input did not carry, so there is nothing to admit and nothing a
                        // later milestone will change; a picture with NO a:blip states no bytes at
                        // all. Both are already reported as themselves — DrawingFrames gives each
                        // its own F-IMG-picture wording off this same Source — and FS-00 §15 rule 2
                        // forbids minting a warning code for a construct FS-01 §2.1's table does
                        // not name one for. The `Embedded` arm below the `when` is unreachable:
                        // DrawingReader sets that value only with a resolved part name, and
                        // Rendlio.Model.PictureSource records the invariant.
                        break;
                }
            }
        }

        return workbook with { Media = media };
    }

    private static void Admit(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        Sheet sheet,
        DrawingFrame frame,
        string partName,
        Dictionary<string, MediaImage> media,
        HashSet<string> decided,
        CheckpointCounter checkpoints)
    {
        if (!decided.Add(partName))
        {
            return;
        }

        // Classified before it is opened, by the package's own declaration, exactly as
        // MediaParts.Report classifies it — the same call, so the two stages can never disagree
        // about what a part is. Everything but the pass-through pair leaves here silently: that
        // stage has already given it W4102 or W4103 and an F-IMG-* occurrence, and §2.1's boundary
        // rules are about not saying one thing twice.
        (MediaFormat format, string codec) = MediaParts.Classify(graph.ContentTypes.For(partName), partName);
        if (format != MediaFormat.PassThrough || !package.TryGetPart(partName, out OpcPart? part))
        {
            return;
        }

        checkpoints.Advance();

        byte[] bytes;
        using (MemoryStream content = package.OpenPart(part))
        {
            bytes = content.ToArray();
        }

        if (!ImageHeader.TryRead(bytes, out ImageHeader header))
        {
            // The package declares a JPEG or a PNG and the bytes are neither — truncated, padded,
            // or some third format under a borrowed content type. W4103's sentence is "Image '{0}'
            // ({1}) not rendered", which is true and is the code §2.1's table already gives to a
            // payload the IR cannot take; the codec token is what the package claimed, because
            // that is the fact the file states and the one a reader has to reconcile. No new code
            // for it: FS-00 §15 rule 2, and the row this lands in is the table's own last one.
            report.Warn(
                ParseWarnings.MediaNotRendered,
                WarningSeverity.Warn,
                [partName, codec],
                ReportLocation.ForObject(null, partName));
            return;
        }

        // FS-12 §11.2, before any decode — and the multiplication is `checked` in a long because
        // the header admits two int dimensions whose product overflows int by a factor of billions,
        // and an overflow that wrapped to a small positive number would walk straight through the
        // guard this line IS.
        long pixels = checked((long)header.Width * header.Height);
        if (pixels > governor.Limits.MaxImagePixels)
        {
            ReportLocation where = DrawingFrames.Locate(sheet, frame);

            report.Warn(
                SecurityWarnings.ImagePixelsExceeded,
                WarningSeverity.Warn,
                [partName, sheet.Name, header.Width, header.Height, governor.Limits.MaxImagePixels],
                where);
            report.Add(Features.F_SEC_ImageGuard, FeatureStatus.Skipped, where, GuardSkippedDetail);
            return;
        }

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
        // What is deliberately NOT recorded here is EXIF orientation. header.JpegExifOrientation
        // can say the picture should be rotated or mirrored, FS-01 §2.1 states no rule for it, and
        // the bytes go onto the model exactly as written either way — so at this milestone nothing
        // has been approximated: no stage paints a picture, and an `approximated` occurrence would
        // claim a rendering that did not happen. The deviation becomes real at the moment a painter
        // decides not to apply the transform, which is where FS-00 §3 R2 puts the entry. FS-01
        // OPEN-43 carries the question, the probe task and that siting; the same row covers PNG's
        // gAMA/iCCP/sRGB chunks, which are unread here for the same reason.
        media.Add(
            partName,
            new MediaImage(
                partName,
                header.Codec == ImageCodec.Png ? PngToken : JpegToken,
                bytes,
                header.Width,
                header.Height,
                header.HasAlpha));
    }
}
