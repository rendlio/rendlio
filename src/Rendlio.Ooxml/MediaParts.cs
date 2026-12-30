using System.Collections.Frozen;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Which of FS-01 §2.1's three image arms a media part falls in, decided from what the package
/// declares the part to be — never from its bytes.
/// </summary>
public enum MediaFormat
{
    /// <summary>
    /// A format the package declares and §2.1 names neither a pass-through nor a metafile. §2.1's
    /// raster arm is written as "any other raster format", so this is where an unrecognised
    /// declaration lands; FS-01 <b>OPEN-38</b> records the question.
    /// </summary>
    Unrecognised,

    /// <summary>§2.1's pass-through half: JPEG or PNG, the two payloads FS-08 §3's IR admits.</summary>
    PassThrough,

    /// <summary>
    /// A raster §2.1 transcodes to PNG: BMP, GIF or TIFF. The images module
    /// (<c>Rendlio.Images.MediaNormalisation</c>) opens, decodes and reports it — or, when only
    /// pictures inside a group embed it, reports it without opening it (RE-1253);
    /// <see cref="MediaParts.Report"/> says nothing about it.
    /// </summary>
    Raster,

    /// <summary>An EMF or WMF vector metafile. Unsupported at every milestone — the row is OUT.</summary>
    Metafile,
}

/// <summary>
/// FS-01 §2.1's <c>xl/media/*</c> row for the parts no stage opens: what the report owes a picture
/// whose declared format nothing in this release decodes.
/// </summary>
/// <remarks>
/// <para><b>What is left here, and why the raster arm is not.</b> §2.1's image rule has four arms:
/// JPEG and PNG pass through; BMP, GIF and TIFF are transcoded to PNG (<b>W4101</b>,
/// <c>F-IMG-transcode</c>); EMF and WMF are refused (<b>W4102</b>, <c>F-IMG-metafile</c>, exit 2);
/// and a declared format §2.1 names none of is reported (<b>W4103</b>, <c>F-IMG-transcode</c>
/// <c>unsupported</c>, FS-01 <b>OPEN-38</b>). The first two arms <em>open</em> the part, which is the
/// images module's (<c>Rendlio.Images.MediaNormalisation</c>) one stage later, over the model — and
/// since RE-1253 that module transcodes a raster and reports it: W4101 and <c>rendered</c> when it
/// decodes, W4103 and <c>unsupported</c> naming the refusal when its decoder declines it, and
/// W4103 and <c>unsupported</c> without opening it when only pictures inside a group embed it. So
/// this stage says nothing about a raster; it used to report every one as W4103, and a second
/// sentence about one picture is what §2.1 forbids. The other two arms are opened by nobody, because nothing
/// in this release decodes them, and they are reported here, from the declaration, before any part
/// is read: FS-00 §7 allows neither silence, and <c>docs/RUBRIC.md</c> §8 states the same
/// requirement as a gate — a tag beyond the release under test must appear in <c>features[]</c>
/// with a status that is not <c>rendered</c> and a count of at least one.</para>
/// <para><b>Declared format, not sniffed bytes.</b> <c>[Content_Types].xml</c> is where the package
/// commits to what each part is, and the extension is what a codec sniffer has before it opens a
/// byte; both are read, in that order. Nothing here decompresses a media part — §1.2 rule 3, and
/// the reason a hostile EMF cannot reach a decoder through this stage.</para>
/// <para><b>Drawing-sourced parts only.</b> §2.1 reaches <c>xl/media/*</c> through
/// <c>xl/drawings/drawingN.xml</c>, and an <c>image</c> relationship declared by some other part is
/// a different construct with a different owner: a worksheet's is the sheet background, reported by
/// FS-03 §10 as <c>W3015</c> + <c>F-LAY-background</c> (and reporting it here as well would put two
/// sentences about one picture in the report and take a background-only workbook to exit 2, which
/// §10 explicitly does not want — Excel never prints one). An image reached from a <b>chart</b> part
/// belongs to FS-05 with the rest of the chart, and that path is live rather than hypothetical:
/// a chart part is read rather than <see cref="PartReadMode.Detected"/> — fully parsed when the
/// ECMA <c>chart</c> type conferred <see cref="PartRole.Chart"/>, streamed when the Microsoft
/// <c>chartEx</c> type did — and <see cref="OpcPartGraph"/>'s walk skips only
/// <see cref="PartReadMode.Detected"/> and <see cref="PartRole.Unknown"/>, so a chart's own
/// <c>.rels</c> are read and its picture fill does arrive here. It is no longer a silence either:
/// FS-05 §12 reports the chart it belongs to — <b>W4021</b> and a <c>features[]</c> entry per
/// construct — so the hand-off has somewhere to land. <see cref="Report"/> therefore matches each image's
/// <see cref="GraphPart.Source"/> — a part <em>name</em> — against the names of the parts whose role
/// is <see cref="PartRole.Drawing"/>. Both negative arms are pinned:
/// <c>MediaPartsTests.A_worksheet_sourced_image_is_left_to_FS_03</c> and
/// <c>A_chart_sourced_image_is_left_to_FS_05</c>, each asserting the silence <em>and</em> that the
/// part it drops really reached the graph.</para>
/// <para><b>One entry per part, one warning per part.</b> Unlike the placeholder-free templates in
/// <see cref="DetectOnlyParts"/>, both codes here carry the part's own name, so each part is a
/// different sentence and there is nothing to collapse. A part two drawings embed is still one
/// picture and is reported once.</para>
/// <para><b>Locations name the OPC part.</b> FS-09 §2's model is <c>(sheet, ref, objectId)</c> and
/// a media part belongs to no cell; which sheet anchors it is knowable only from the drawing's own
/// anchors, and this stage is handed a part graph rather than a model — <see cref="DrawingReader"/>
/// resolves the same <c>r:embed</c> onto the sheet that carries it, and does so a stage later, after
/// the worksheet the drawing hangs off has been read. So <c>objectId</c> carries the part name — the
/// reading FS-01 <b>OPEN-12</b> records for W1008 and the one <see cref="DetectOnlyParts"/> already
/// takes.</para>
/// </remarks>
public static class MediaParts
{
    private const string MetafileDetail =
        "An EMF/WMF vector metafile is present and nothing is drawn in its anchor rectangle "
        + "(FS-01 §2.1). Vector metafile rendering is out of scope permanently, so this is the "
        + "final reading rather than a milestone gap.";

    private const string UnrecognisedDetail =
        "An anchored picture's media part is declared as a format FS-01 §2.1 names neither as a "
        + "pass-through (JPEG, PNG), a transcode (BMP, GIF, TIFF) nor a metafile, so no stage decodes "
        + "it (FS-01 OPEN-38). The picture's own F-IMG-picture entry says whether anything is drawn "
        + "in its anchor rectangle.";

    /// <summary>The codec token <b>W4102</b>/<b>W4103</b> name a part by when nothing else is known.</summary>
    internal const string UnknownCodec = "unknown";

    /// <summary>
    /// The content types the formats §2.1 names are declared with. The five in the committed
    /// fixtures (<c>image/bmp</c>, <c>image/gif</c>, <c>image/tiff</c>, <c>image/x-emf</c>,
    /// <c>image/x-wmf</c>) plus the pass-through pair, and nothing invented beside them: a
    /// spelling this table does not hold falls to the extension and then to
    /// <see cref="MediaFormat.Unrecognised"/>, which is reported rather than guessed at.
    /// </summary>
    private static readonly FrozenDictionary<string, (MediaFormat Format, string Codec)> ByContentType =
        new Dictionary<string, (MediaFormat, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = (MediaFormat.PassThrough, "jpeg"),
            ["image/png"] = (MediaFormat.PassThrough, "png"),
            ["image/bmp"] = (MediaFormat.Raster, "bmp"),
            ["image/gif"] = (MediaFormat.Raster, "gif"),
            ["image/tiff"] = (MediaFormat.Raster, "tiff"),
            ["image/x-emf"] = (MediaFormat.Metafile, "emf"),
            ["image/x-wmf"] = (MediaFormat.Metafile, "wmf"),
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The extensions the same formats are written with. Read only when the package declares no
    /// content type for the part at all, or declares one this module does not recognise.
    /// </summary>
    private static readonly FrozenDictionary<string, (MediaFormat Format, string Codec)> ByExtension =
        new Dictionary<string, (MediaFormat, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["jpg"] = (MediaFormat.PassThrough, "jpeg"),
            ["jpeg"] = (MediaFormat.PassThrough, "jpeg"),
            ["png"] = (MediaFormat.PassThrough, "png"),
            ["bmp"] = (MediaFormat.Raster, "bmp"),
            ["gif"] = (MediaFormat.Raster, "gif"),
            ["tif"] = (MediaFormat.Raster, "tiff"),
            ["tiff"] = (MediaFormat.Raster, "tiff"),
            ["emf"] = (MediaFormat.Metafile, "emf"),
            ["wmf"] = (MediaFormat.Metafile, "wmf"),
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reports every drawing-anchored media part whose declared format no stage opens — a metafile,
    /// or a format §2.1 does not name. A pass-through or raster part is the images module's.
    /// </summary>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Idempotent per part, not per call, exactly as <see cref="DetectOnlyParts.Report"/> is: the
    /// pipeline calls it once, immediately after the graph is built, and calling it twice for one
    /// graph would double every entry.
    /// </remarks>
    public static void Report(OpcPartGraph graph, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(report);

        // The part names of every drawing in the package, so the source filter below is a lookup
        // rather than a scan per image. A drawing whose own target the container does not hold has
        // no name to embed anything by, so it contributes nothing.
        var drawings = new HashSet<string>(OpcPartName.Comparer);
        foreach (GraphPart part in graph.OfRole(PartRole.Drawing))
        {
            if (part.Part is not null)
            {
                drawings.Add(part.Part.Name);
            }
        }

        var seen = new HashSet<string>(OpcPartName.Comparer);

        foreach (GraphPart part in graph.OfRole(PartRole.Image))
        {
            // A missing or external target has no bytes and no format to name. An unreachable
            // picture is the drawing's problem to state, not this stage's, and §2's walk has
            // already recorded the dangling arrow.
            if (part.Part is null || !drawings.Contains(part.Source) || !seen.Add(part.Part.Name))
            {
                continue;
            }

            string name = part.Part.Name;
            var where = ReportLocation.ForObject(null, name);
            (MediaFormat format, string codec) = Classify(graph.ContentTypes.For(name), name);

            switch (format)
            {
                case MediaFormat.Metafile:
                    report.Warn(
                        ParseWarnings.MetafileNotRendered,
                        WarningSeverity.Warn,
                        [name, codec],
                        where);
                    report.Add(Features.F_IMG_Metafile, FeatureStatus.Unsupported, where, MetafileDetail);
                    break;

                case MediaFormat.Unrecognised:
                    report.Warn(
                        ParseWarnings.MediaNotRendered,
                        WarningSeverity.Warn,
                        [name, codec],
                        where);
                    report.Add(Features.F_IMG_Transcode, FeatureStatus.Unsupported, where, UnrecognisedDetail);
                    break;

                case MediaFormat.Raster:
                    // §2.1's transcode half, and this stage is silent about it for the reason the
                    // pass-through arm below is: another stage speaks. The images module opens the
                    // part a stage later and owes it exactly one sentence — W4101 with `rendered` or
                    // `approximated` when it decodes, W4103 with `unsupported` and the decoder's
                    // refusal when it does not — and this stage, which reads no byte, cannot say
                    // which of those is true. It used to say W4103 for every raster, which was the
                    // honest sentence while nothing decoded one (RE-1253 retired it).
                    //
                    // A raster only frames that do not print embed is opened by nobody and earns no
                    // entry at all, because it affects no output (FS-01 §2.1's hidden-frame rule).
                    // One only pictures inside a group embed is opened by nobody either, and the
                    // images module reports it — W4103 and `unsupported` — because nothing in this
                    // release draws a picture a group holds (FS-01 §2.1's grouped-raster rule).
                    break;

                case MediaFormat.PassThrough:
                default:
                    // §2.1's pass-through half, and this stage stays silent about it — because
                    // another stage speaks rather than because nothing does. OPEN-38 (b)'s gap is
                    // closed: Features.F_IMG_Picture is recorded once per anchored picture FRAME by
                    // FS-03 §14.1's layer-7 picture arm, which draws the frame from the media table
                    // (it was the pre-render DrawingFrames pass's until that arm landed), and is
                    // located by the sheet and the anchor's top-left cell instead of by this part
                    // name. Emitting it here as well would put two sentences about one picture in
                    // the report — the boundary this type's remarks already draw for the background
                    // and chart-sourced arms — and would count a part two frames embed once where
                    // the page draws it twice.
                    //
                    // The two codec rows above are a different claim and are unaffected: they are
                    // about what a part's BYTES are, this silence is about whether a picture is
                    // anchored, and an EMF picture legitimately earns both sentences.
                    break;
            }
        }
    }

    /// <summary>
    /// Decides which §2.1 arm a media part falls in, and the token <b>W4102</b>/<b>W4103</b> name
    /// it by.
    /// </summary>
    /// <param name="contentType">
    /// What <c>[Content_Types].xml</c> declares the part to be, or <see langword="null"/> when the
    /// package declares nothing for it.
    /// </param>
    /// <param name="partName">
    /// The part name, whose extension — read by <see cref="ContentTypeMap.ExtensionOf"/>, so both
    /// sources agree on what an extension is — is the fallback.
    /// </param>
    /// <returns>The arm, and the codec token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is null.</exception>
    /// <remarks>
    /// The content type wins because it is the package's own commitment; the extension is read
    /// when that commitment is absent or is a spelling this module does not know. When neither
    /// resolves, the codec token is the declared content type — the fact the file actually stated —
    /// falling back to the extension and then to <c>unknown</c>, so the warning always names
    /// something a reader can act on.
    /// </remarks>
    public static (MediaFormat Format, string Codec) Classify(string? contentType, string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);

        string? declared = contentType?.Trim();
        if (declared is not null && ByContentType.TryGetValue(declared, out (MediaFormat, string) known))
        {
            return known;
        }

        string extension = ContentTypeMap.ExtensionOf(partName);
        if (ByExtension.TryGetValue(extension, out (MediaFormat, string) guessed))
        {
            return guessed;
        }

        string token = declared is { Length: > 0 }
            ? declared
            : extension.Length > 0 ? extension : UnknownCodec;

        return (MediaFormat.Unrecognised, token);
    }
}
