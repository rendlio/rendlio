using System.Collections.Frozen;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Which of FS-01 §2.1's image arms a media part falls in, decided from what the package declares
/// the part to be — never from its bytes.
/// </summary>
public enum MediaFormat
{
    /// <summary>
    /// A format the package declares and §2.1 names in none of its arms — <c>image/webp</c>, a
    /// spelling this module does not know, a part declared by nothing. §2.1's last detection row
    /// reports it under <c>F-IMG-transcode</c>, whose title is "non-pass-through image payloads";
    /// FS-01 <b>OPEN-38</b> (a) is where that choice was made, on a corpus census that found no
    /// such part.
    /// </summary>
    Unrecognised,

    /// <summary>§2.1's pass-through half: JPEG or PNG, the two payloads FS-08 §3's IR admits.</summary>
    PassThrough,

    /// <summary>
    /// A raster §2.1 transcodes to PNG: BMP, GIF or TIFF. The images module
    /// (<c>Rendlio.Images.MediaNormalisation</c>) opens, decodes and reports it;
    /// <see cref="MediaParts.Report"/> says nothing about it.
    /// </summary>
    Raster,

    /// <summary>An EMF or WMF vector metafile. Unsupported at every milestone — the row is OUT.</summary>
    Metafile,

    /// <summary>
    /// An SVG part — <c>image/svg+xml</c>, or a <c>.svg</c> extension when the package declares
    /// nothing this module recognises. Not a codec at all: FS-01 §2.1.1 translates it to IR paths
    /// in <c>Rendlio.Layout</c> and reports it per <em>picture</em>, at the moment the picture is
    /// drawn, rather than per part here (RE-1254).
    /// </summary>
    Svg,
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
/// decodes, W4103 and <c>unsupported</c> naming the refusal when its decoder declines it. So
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
/// <para><b>And the metafiles of embedded objects.</b> An embedded object and an ActiveX control show
/// themselves by a picture, nearly always an EMF, which hangs on the sheet's legacy drawing and not on
/// its <c>drawing</c> part. Excel prints it, so <see cref="Report"/> names it under the same code and id
/// as an anchored one (RE-1933). The object has its own entry beside it
/// (<see cref="DetectOnlyParts"/>), as an EMF picture has one for the frame and one for the bytes. A
/// metafile on the legacy drawing of a sheet without any such object is a note's background or the
/// picture of a header, which other sections own, and nothing is said about it here.</para>
/// <para><b>Drawing-sourced parts only, for everything else.</b> §2.1 reaches <c>xl/media/*</c> through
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
/// construct — so the hand-off has somewhere to land. <see cref="FromDrawings"/> therefore matches each image's
/// <see cref="GraphPart.Source"/> — a part <em>name</em> — against the names of the parts whose role
/// is <see cref="PartRole.Drawing"/>. Both negative arms are pinned:
/// <c>MediaPartsTests.A_worksheet_sourced_image_is_left_to_FS_03</c> and
/// <c>A_chart_sourced_image_is_left_to_FS_05</c>, each asserting the silence <em>and</em> that the
/// part it drops really reached the graph.</para>
/// <para><b>An SVG part is classified here and reported elsewhere</b> (FS-01 §2.1.1, RE-1254).
/// <see cref="Classify"/> gives it an arm of its own, <see cref="MediaFormat.Svg"/>, so that the
/// images module admits its bytes for the translator and so that it stops falling through to the
/// last detection row, where it used to read as an image nothing draws while its picture's PNG
/// fallback was being drawn. What a reader is owed about it is a sentence about the picture —
/// rendered as vector, approximated, or not drawn — which only layer 7's picture arm can write, so
/// <see cref="Report"/> says nothing about an SVG part.</para>
/// <para><b>One entry per part, one warning per part.</b> Unlike the placeholder-free templates in
/// <see cref="DetectOnlyParts"/>, both codes here carry the part's own name, so each part is a
/// different sentence and there is nothing to collapse. A part two drawings embed is still one
/// picture and is reported once.</para>
/// <para><b>Locations name the OPC part.</b> FS-09 §2's model is <c>(sheet, ref, objectId)</c> and
/// a media part belongs to no cell; which sheet anchors it is knowable only from the drawing's own
/// anchors, and this stage is handed a part graph rather than a model — <see cref="DrawingReader"/>
/// resolves the same <c>r:embed</c> onto the sheet that carries it, and does so a stage later, after
/// the worksheet the drawing hangs off has been read. So <c>objectId</c> carries the part name — the
/// reading FS-01 <b>OPEN-12</b> records for a strict workbook and the one <see cref="DetectOnlyParts"/> already
/// takes.</para>
/// </remarks>
public static class MediaParts
{
    private const string MetafileDetail =
        "An EMF/WMF vector metafile is present, as a picture or as what an embedded object or a control "
        + "shows, and nothing is drawn in its anchor rectangle (FS-01 §2.1). Vector metafile rendering "
        + "is out of scope permanently, so this is the final reading rather than a milestone gap.";

    private const string UnrecognisedDetail =
        "An anchored picture's media part is declared as a format FS-01 §2.1 names neither as a "
        + "pass-through (JPEG, PNG), a transcode (BMP, GIF, TIFF) nor a metafile, so no stage decodes "
        + "it (FS-01 OPEN-38). The picture's own F-IMG-picture entry says whether anything is drawn "
        + "in its anchor rectangle.";

    /// <summary>The codec token <b>W4102</b>/<b>W4103</b> name a part by when nothing else is known.</summary>
    internal const string UnknownCodec = "unknown";

    /// <summary>
    /// The codec token an SVG part carries — on <see cref="Classify"/>'s answer and on the
    /// <c>Rendlio.Model.MediaImage</c> the images module admits it as (FS-01 §2.1.1).
    /// </summary>
    public const string SvgCodec = "svg";

    /// <summary>
    /// The one <c>detail</c> every <c>F-IMG-svg</c> <c>unsupported</c> occurrence carries, whichever
    /// stage records it.
    /// </summary>
    /// <remarks>
    /// Two stages record that occurrence and they share one aggregate, whose detail is the first one
    /// recorded (FS-09 §6): the images module, for an SVG part no picture embeds, and
    /// layer 7's picture arm, for an SVG picture nothing is drawn for. So the sentence is one
    /// constant, held where both can reach it, and it names both cases.
    /// </remarks>
    public const string SvgNotDrawnDetail =
        "An SVG picture is present and nothing is drawn for it (FS-01 §2.1.1): its SVG carries a "
        + "construct this release does not carry and it has no usable PNG fallback blip to draw "
        + "instead, or nothing places it, or it is a shape's picture fill, which no stage of this "
        + "release draws. W4104 names the picture, or the SVG part when no picture embeds it.";

    /// <summary>
    /// The content types the formats §2.1 names are declared with. The five in the committed
    /// fixtures (<c>image/bmp</c>, <c>image/gif</c>, <c>image/tiff</c>, <c>image/x-emf</c>,
    /// <c>image/x-wmf</c>), the pass-through pair and §2.1.1's <c>image/svg+xml</c>, and nothing
    /// invented beside them: a spelling this table does not hold falls to the extension and then to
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
            ["image/svg+xml"] = (MediaFormat.Svg, SvgCodec),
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
            ["svg"] = (MediaFormat.Svg, SvgCodec),
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reports every media part whose declared format no stage opens: a drawing-anchored metafile or
    /// format §2.1 does not name, and the metafile an embedded object or a control shows itself by. A
    /// pass-through or raster part is the images module's.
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

        IReadOnlyList<string> anchored = FromDrawings(graph);
        foreach (string name in anchored)
        {
            var where = ReportLocation.ForObject(null, name);
            (MediaFormat format, string codec) = Classify(graph.ContentTypes.For(name), name);

            switch (format)
            {
                case MediaFormat.Svg:
                    // FS-01 §2.1.1, and this stage stays silent about it for the reason the
                    // pass-through arm below does: another stage speaks. An SVG part is not a codec
                    // question — the translator draws it as vector — and §2.1.1's sentence is about
                    // a PICTURE: layer 7's picture arm records one F-IMG-svg occurrence per anchored
                    // frame when it decides what to draw, and a part two pictures share is reported
                    // twice there, which a per-part sentence here could only contradict. The SVG
                    // parts no anchored picture reaches are not dropped either: the images module,
                    // which is the first stage that knows the frames, reports those (W4104).
                    break;

                case MediaFormat.Metafile:
                    ReportMetafile(name, codec, report);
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

        foreach (string name in OfObjects(graph).Except(anchored, OpcPartName.Comparer))
        {
            (MediaFormat format, string codec) = Classify(graph.ContentTypes.For(name), name);
            if (format == MediaFormat.Metafile)
            {
                ReportMetafile(name, codec, report);
            }
        }
    }

    private static void ReportMetafile(string name, string codec, ReportBuilder report)
    {
        var where = ReportLocation.ForObject(null, name);
        report.Warn(ParseWarnings.MetafileNotRendered, WarningSeverity.Warn, [name, codec], where);
        report.Add(Features.F_IMG_Metafile, FeatureStatus.Unsupported, where, MetafileDetail);
    }

    /// <summary>
    /// The media parts §2.1's detection rows are about: every <c>image</c> part the graph reached
    /// from a <c>drawing</c> part and the container holds, once each, in the graph's own order.
    /// </summary>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <returns>The part names, each once however many drawings embed it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// The filter this type's remarks state — drawing-sourced only, so a sheet background (FS-03
    /// §10) and a chart's picture fill (FS-05 §12) stay with the modules that own them — published so
    /// that a stage after this one asks the same question of the same graph and cannot answer it
    /// differently: the images module reads it to find the SVG parts no anchored picture reaches.
    /// </para>
    /// <para>
    /// A missing or external target has no bytes and no format to name, so it is not listed: an
    /// unreachable picture is the drawing's problem to state, and §2's walk has already recorded the
    /// dangling arrow.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<string> FromDrawings(OpcPartGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return ImagesOf(graph, graph.OfRole(PartRole.Drawing));
    }

    /// <summary>
    /// The pictures of the embedded objects and controls: every <c>image</c> part that hangs on the legacy
    /// drawing of a sheet which has such an object, once each.
    /// </summary>
    private static List<string> OfObjects(OpcPartGraph graph)
    {
        HashSet<string> sheets = new(
            graph.OfRole(PartRole.EmbeddedObject).Select(static part => part.Source),
            OpcPartName.Comparer);
        return ImagesOf(graph, graph.OfRole(PartRole.VmlDrawing).Where(part => sheets.Contains(part.Source)));
    }

    private static List<string> ImagesOf(OpcPartGraph graph, IEnumerable<GraphPart> sources)
    {
        // The part names of the sources, so the filter below is a lookup rather than a scan per image. A
        // drawing whose own target the container does not hold has no name to embed anything by, so it
        // contributes nothing.
        HashSet<string> drawings = new(OpcPartName.Comparer);
        foreach (GraphPart part in sources)
        {
            if (part.Part is not null)
            {
                drawings.Add(part.Part.Name);
            }
        }

        var seen = new HashSet<string>(OpcPartName.Comparer);
        var parts = new List<string>();

        foreach (GraphPart part in graph.OfRole(PartRole.Image))
        {
            if (part.Part is not null && drawings.Contains(part.Source) && seen.Add(part.Part.Name))
            {
                parts.Add(part.Part.Name);
            }
        }

        return parts;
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
