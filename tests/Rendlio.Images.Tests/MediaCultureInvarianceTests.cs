using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images.Tests;

/// <summary>
/// FS-00 §3 R4 over this module: the same container produces the same media table and the same
/// warnings under any thread culture.
/// </summary>
/// <remarks>
/// <para><b>Two cultures, chosen for what each one breaks.</b> <c>de-DE</c> groups and separates
/// numbers differently, which is what would show in <b>W8106</b>'s <c>{width}x{height}</c> and its
/// pixel cap if any of them were formatted against the ambient culture. <c>tr-TR</c> is the
/// dotted/dotless-I case: a comparison or a case fold done culture-sensitively puts
/// <c>IMAGE1.PNG</c> and <c>image1.png</c> in different buckets there and nowhere else, which is
/// exactly the lookup <see cref="WorkbookModel.Media"/> performs.</para>
/// <para><b>The culture is set on the running thread</b> rather than injected, because the defect
/// this guards against is ambient by construction: a <c>ToUpper()</c> or a <c>ToString()</c>
/// without a culture reads <see cref="CultureInfo.CurrentCulture"/>, and a rig that passed one
/// explicitly would exercise the path that is already correct. Restored in a <c>finally</c> so a
/// failure cannot leak the culture into the next test on this thread.</para>
/// </remarks>
public sealed class MediaCultureInvarianceTests
{
    public static TheoryData<string> Cultures => new() { "de-DE", "tr-TR" };

    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_media_table_and_its_warnings_do_not_move_with_the_culture(string culture)
    {
        byte[] container = MediaPackages.Build(
            "Pictures",
            [
                new MediaPart("xl/media/IMAGE1.PNG", "png", "image/png", ImageGuardFixtures.Png(2, 2)),
                new MediaPart(
                    "xl/media/image2.png",
                    "png",
                    "image/png",
                    ImageGuardFixtures.Png(ImageGuardFixtures.BombEdge, ImageGuardFixtures.BombEdge)),
            ],
            [
                new PictureFrame("Small", MediaPart.EmbedId(0)),
                new PictureFrame("Huge", MediaPart.EmbedId(1)),
            ]);

        MediaRunResult invariant = Under(CultureInfo.InvariantCulture, () => MediaRun.Of(container));
        MediaRunResult localised = Under(new CultureInfo(culture), () => MediaRun.Of(container));

        // The self-check, and it is the point: this project opts out of the repo-wide
        // InvariantGlobalization so that these two names resolve to real ICU data, and a suite
        // whose hostility depended on a build switch would go quietly vacuous the day the switch
        // moved. If the culture is not actually hostile, this fails here rather than passing above.
        Under(new CultureInfo(culture), () => Hostile(culture));

        // The key the model is asked for is spelled the OTHER way round from the part name, so a
        // culture-sensitive fold is what this line catches under tr-TR.
        localised.Media.Keys.Order(StringComparer.Ordinal)
            .ShouldBe(invariant.Media.Keys.Order(StringComparer.Ordinal));
        localised.Media.ContainsKey("xl/media/image1.png").ShouldBeTrue();

        MediaImage small = localised.Media["xl/media/image1.png"];
        small.Width.ShouldBe(2);
        small.Height.ShouldBe(2);
        small.Codec.ShouldBe("png");

        // And the message a localised run writes is the message an invariant one writes — the
        // dimensions and the cap are rendered by the engine, not by the host's number formatter.
        ReportWarning skipped = localised.Warning(SecurityWarnings.ImagePixelsExceeded);
        skipped.Message.ShouldBe(invariant.Warning(SecurityWarnings.ImagePixelsExceeded).Message);
        skipped.Message.ShouldContain("12000x12000");
    }

    /// <summary>
    /// The transcode (RE-1253) under the same two cultures: the three PNGs <c>IMG/raster-transcode</c>
    /// admits are the same bytes, and every sentence about them — W4101's codec tokens, the
    /// <c>rendered</c> detail, and an <c>approximated</c> one whose count the engine formats — reads
    /// the same.
    /// </summary>
    /// <param name="culture">The hostile culture.</param>
    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_transcoded_payloads_and_their_sentences_do_not_move_with_the_culture(string culture)
    {
        byte[] container = File.ReadAllBytes(RepoPaths.FixtureInput("IMG/raster-transcode"));

        MediaRunResult invariant = Under(CultureInfo.InvariantCulture, () => MediaRun.Of(container));
        MediaRunResult localised = Under(new CultureInfo(culture), () => MediaRun.Of(container));
        Under(new CultureInfo(culture), () => Hostile(culture));

        localised.Media.Count.ShouldBe(3);
        foreach ((string part, MediaImage image) in invariant.Media)
        {
            MediaRun.Sha256(localised.Media[part].Bytes).ShouldBe(MediaRun.Sha256(image.Bytes), part);
        }

        localised.Warnings.Select(static warning => warning.Message)
            .ShouldBe(invariant.Warnings.Select(static warning => warning.Message));
        localised.Diagnosis.Features.Select(static entry => (entry.Id, entry.Status, entry.Count, entry.Detail))
            .ShouldBe(invariant.Diagnosis.Features.Select(static entry => (entry.Id, entry.Status, entry.Count, entry.Detail)));

        // The one detail the transcode formats a number into, spelled by the engine and not by the
        // host's number formatter.
        Under(new CultureInfo(culture), () => MediaNormalisation.ApproximatedDetail(1_234, false, 1))
            .ShouldNotBeNull()
            .ShouldContain("an animated GIF of 1234 frames — its first frame is drawn and the other 1233 are dropped");
    }

    /// <summary>
    /// Proves the ambient culture really differs from the invariant one in the way this test needs
    /// it to. <c>de-DE</c> writes a comma decimal separator; <c>tr-TR</c> upper-cases <c>i</c> to a
    /// dotted <c>İ</c>, which is what breaks a culture-sensitive part-name fold.
    /// </summary>
    private static bool Hostile(string culture)
    {
        if (string.Equals(culture, "tr-TR", StringComparison.Ordinal))
        {
            "image1".ToUpper(CultureInfo.CurrentCulture).ShouldNotBe("IMAGE1");
            return true;
        }

        1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
        return true;
    }

    private static T Under<T>(CultureInfo culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }
}
