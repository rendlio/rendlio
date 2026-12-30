using System.Text;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images.Tests;

/// <summary>
/// FS-01 §2.1.1 in the images module (RE-1254): an SVG picture's SVG part admitted beside its PNG
/// fallback, the rules a part's admission follows, and the per-part sentence for the SVG parts no
/// anchored picture embeds.
/// </summary>
/// <remarks>
/// Driven over real containers through the real part graph and §3.1 intake (<see cref="MediaRun"/>),
/// like <see cref="MediaNormalisationTests"/>, whose package builder writes the SVG picture in the
/// shape Excel writes one.
/// </remarks>
public sealed class MediaNormalisationSvgTests
{
    private const string Sheet = "Pictures";

    private const string SvgText =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="10" height="10"/></svg>""";

    private static readonly byte[] SvgBytes = Encoding.UTF8.GetBytes(SvgText);

    /// <summary>
    /// Both payloads of an SVG picture are admitted: the PNG through the pass-through arm, the SVG
    /// verbatim under the codec <c>svg</c> with no bounds — the translator owns its geometry.
    /// </summary>
    [Fact]
    public void An_svg_pictures_two_payloads_are_both_admitted()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), Svg()],
            [SvgPicture("Icon", png: 0, svg: 1)]));

        run.Media.Count.ShouldBe(2);
        run.Media["xl/media/image1.png"].Codec.ShouldBe("png");

        MediaImage svg = run.Media["xl/media/image2.svg"];
        svg.Codec.ShouldBe(MediaParts.SvgCodec);
        svg.Width.ShouldBe(0);
        svg.Height.ShouldBe(0);
        svg.HasAlpha.ShouldBeFalse();
        MediaRun.Sha256(svg.Bytes).ShouldBe(MediaRun.Sha256(SvgBytes), "verbatim — nothing parsed or rewritten");

        // Nothing at this stage is a sentence about the picture: layer 7 writes its F-IMG-svg one.
        run.MediaWarnings.ShouldBeEmpty();
        run.Report.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Svg || entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>A hidden SVG picture's parts are never opened — FS-03 OPEN-50's rule for every picture.</summary>
    [Fact]
    public void A_hidden_svg_pictures_parts_are_not_opened()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), Svg()],
            [SvgPicture("Hidden icon", png: 0, svg: 1) with { Hidden = true }]));

        run.Media.ShouldBeEmpty();

        // And it is still an anchored picture's part, so the per-part sentence is not raised for it:
        // layer 7 grades the hidden picture skipped, under F-IMG-svg.
        run.Count(ParseWarnings.SvgNotRendered).ShouldBe(0);
        run.HasFeature(Features.F_IMG_Svg, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    /// <summary>
    /// The declared format decides, as for every part here: an <c>asvg:svgBlip</c> naming a part the
    /// package declares a PNG is not admitted as an SVG — and an SVG the package declares by
    /// extension alone is.
    /// </summary>
    [Fact]
    public void An_svg_part_is_admitted_by_what_the_package_declares()
    {
        MediaRunResult notSvg = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), new MediaPart("xl/media/image2.bin", "bin", "image/png", SvgBytes)],
            [SvgPicture("Mislabelled", png: 0, svg: 1)]));

        notSvg.Media.Keys.ShouldBe(["xl/media/image1.png"]);

        MediaRunResult byExtension = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), new MediaPart("xl/media/image2.svg", "svg", "application/octet-stream", SvgBytes)],
            [SvgPicture("Undeclared", png: 0, svg: 1)]));

        byExtension.Media["xl/media/image2.svg"].Codec.ShouldBe(MediaParts.SvgCodec);
    }

    /// <summary>
    /// A PNG blip that dangles beside an SVG the package holds raises no <b>W4106</b>: the picture is
    /// §2.1.1's, drawn from its SVG or reported by layer 7's W4104 — and the same dangling blip with no
    /// SVG beside it still raises one.
    /// </summary>
    [Fact]
    public void A_dangling_blip_beside_a_resolving_svg_is_left_to_the_svg_arm()
    {
        MediaRunResult withSvg = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png() with { Committed = false }, Svg()],
            [SvgPicture("Icon", png: 0, svg: 1)]));

        withSvg.Count(ParseWarnings.PictureBytesMissing).ShouldBe(0);
        withSvg.Media.Keys.ShouldBe(["xl/media/image2.svg"]);

        MediaRunResult withoutSvg = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png() with { Committed = false }],
            [new PictureFrame("Plain", MediaPart.EmbedId(0))]));

        withoutSvg.Count(ParseWarnings.PictureBytesMissing).ShouldBe(1);
    }

    /// <summary>
    /// An SVG part the drawing reaches and no anchored picture embeds — here, a picture inside a
    /// group, which no painter reaches yet (RE-1857) — takes §2.1's per-part sentence: one W4104 and
    /// one <c>F-IMG-svg</c> <c>unsupported</c>, named by the part.
    /// </summary>
    [Fact]
    public void An_svg_part_no_anchored_picture_embeds_is_reported_once_by_its_name()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), Svg()],
            [
                SvgPicture("Grouped icon", png: 0, svg: 1) with { InGroup = true },
                SvgPicture("Second grouped icon", png: 0, svg: 1) with { InGroup = true },
            ]));

        ReportWarning warning = run.Warning(ParseWarnings.SvgNotRendered);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("SVG picture 'xl/media/image2.svg' not rendered.");
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("xl/media/image2.svg");

        FeatureEntry entry = run.Feature(Features.F_IMG_Svg, FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1, "one part, two grouped pictures: the per-part rule §2.1's detection rows state");
        entry.Detail.ShouldBe(MediaParts.SvgNotDrawnDetail);
        run.ExitCode.ShouldBe(2);

        // The grouped pictures' parts are never opened — MediaNormalisation walks anchored frames —
        // and the PNG part, a pass-through payload, earns no sentence here at all.
        run.Media.ShouldBeEmpty();
        run.Count(ParseWarnings.MediaNotRendered).ShouldBe(0);
    }

    /// <summary>
    /// The per-part sentence is for parts no anchored picture names, and no other: a part an
    /// anchored SVG picture embeds is that picture's to report, even when a grouped picture embeds it
    /// too.
    /// </summary>
    [Fact]
    public void A_part_an_anchored_picture_embeds_is_never_reported_by_its_name()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), Svg()],
            [
                SvgPicture("Anchored icon", png: 0, svg: 1),
                SvgPicture("Grouped icon", png: 0, svg: 1) with { InGroup = true },
            ]));

        run.Count(ParseWarnings.SvgNotRendered).ShouldBe(0);
        run.HasFeature(Features.F_IMG_Svg, FeatureStatus.Unsupported).ShouldBeFalse();
        run.Media.ContainsKey("xl/media/image2.svg").ShouldBeTrue();
    }

    private static MediaPart Png() =>
        new("xl/media/image1.png", "png", "image/png", ImageGuardFixtures.Png(1, 1));

    private static MediaPart Svg() =>
        new("xl/media/image2.svg", "svg", "image/svg+xml", SvgBytes);

    private static PictureFrame SvgPicture(string name, int png, int svg) =>
        new(name, MediaPart.EmbedId(png)) { SvgEmbedId = MediaPart.EmbedId(svg) };
}
