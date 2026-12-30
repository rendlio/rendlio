using System.Globalization;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images.Tests;

/// <summary>
/// The module's <em>numbers</em>: where a cap comes from, how many times one sentence is said when
/// a part or a frame repeats, and whether a second pass over one container says the same thing.
/// </summary>
/// <remarks>
/// <para><b>Why these are not in <see cref="MediaNormalisationTests"/>.</b> That file asks what
/// FS-01 §2.1 and FS-12 §11 say about one relationship between a frame and a part, one case at a
/// time, and each of its caps is handed in as a <see cref="ResourceLimits"/> value. The rules here
/// are the ones that only exist <em>between</em> such cases — a cap an operator set reaching the
/// guard that reads it, one part two frames anchor being refused once, one frame's own loss being
/// counted once per frame — and none of them is observable from a single-frame, single-part
/// run.</para>
/// <para><b>The cap tests close a chain neither end of which was open.</b>
/// <c>ResourceLimitsTests.Every_registry_row_actually_moves_when_its_variable_is_set</c> proves
/// that <c>RENDLIO_MAX_IMAGE_PIXELS</c> moves a <see cref="ResourceLimits"/> field, and
/// <see cref="MediaNormalisationTests"/> proves that a field an assertion wrote moves the guard.
/// Neither sees the join: a guard reading the wrong field of the right record would satisfy both
/// and refuse nothing an operator asked it to refuse. So these two drive
/// <see cref="ResourceLimits.FromEnvironment"/> — the resolution an engine really performs, FS-12
/// §5 — and each carries the control that says the variable is what moved the outcome.</para>
/// </remarks>
public sealed class MediaGuardChainTests
{
    private const string Sheet = "Pictures";

    /// <summary>
    /// FS-12 §5's <c>RENDLIO_MAX_IMAGE_PIXELS</c> reaches FS-12 §11.2's bounds guard: the same
    /// container is admitted under the defaults and refused under the variable.
    /// </summary>
    [Fact]
    public void The_pixel_cap_an_environment_variable_sets_is_the_one_the_guard_reads()
    {
        byte[] container = MediaPackages.Build(
            Sheet,
            [Png(ImageGuardFixtures.Png(2, 2))],
            [Embedded("Small Logo")]);

        // The control, and it is the half that makes the other one mean anything: with the
        // variable unset this 2 x 2 PNG is admitted, so a refusal below is the variable's doing
        // and not the payload's.
        MediaRun.Of(container, ResourceLimits.FromEnvironment(Unset)).Media.ShouldHaveSingleItem();

        MediaRunResult capped = MediaRun.Of(
            container,
            ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_IMAGE_PIXELS", "1"))));

        capped.Media.ShouldBeEmpty();
        capped.Warning(SecurityWarnings.ImagePixelsExceeded).Message.ShouldContain("2x2");
        capped.Feature(Features.F_SEC_ImageGuard, FeatureStatus.Skipped).Count.ShouldBe(1);
        capped.Fault.ShouldBeNull();
    }

    /// <summary>
    /// FS-12 §5's <c>RENDLIO_MAX_IMAGES_PER_SHEET</c> reaches FS-12 §11 item 1's count cap: two
    /// anchored pictures pass under the defaults and end the run under the variable.
    /// </summary>
    [Fact]
    public void The_count_cap_an_environment_variable_sets_is_the_one_the_guard_reads()
    {
        byte[] container = MediaPackages.Build(
            Sheet,
            [Png()],
            [Embedded("Logo Left"), Embedded("Logo Right")]);

        MediaRunResult uncapped = MediaRun.Of(container, ResourceLimits.FromEnvironment(Unset));
        uncapped.Fault.ShouldBeNull();
        uncapped.Media.ShouldHaveSingleItem();

        MediaRunResult capped = MediaRun.Of(
            container,
            ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_IMAGES_PER_SHEET", "1"))));

        capped.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.ImagesPerSheet);
        capped.ExitCode.ShouldBe(4);

        // The message quotes the cap the VARIABLE set, not the default the registry ships, which
        // is the whole point of an operator override appearing in a diagnostic.
        string message = capped.Warning(SecurityWarnings.ImagesPerSheetExceeded).Message;
        message.ShouldContain(" 1 ");
        message.ShouldNotContain(
            ResourceLimits.Defaults.MaxImagesPerSheet.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// <b>W4106</b> is counted per <em>frame</em>: two pictures promising bytes the package does
    /// not hold are two losses, each located at its own anchor.
    /// </summary>
    /// <remarks>
    /// The opposite rule to FS-01 §2.1's per-part counting, which the pixel cap below takes, and
    /// the two are a pair: a message about a picture repeats with the picture, a message about a
    /// part does not repeat with the frames that reach it. Both arms read from one
    /// <c>decided</c> set in <see cref="MediaNormalisation"/>, so nothing but an assertion keeps
    /// the dangling arm out of it.
    /// </remarks>
    [Fact]
    public void Each_dangling_frame_earns_its_own_warning()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png() with { Committed = false }],
            [Embedded("Missing Left"), Embedded("Missing Right")]));

        run.Count(ParseWarnings.PictureBytesMissing).ShouldBe(2);

        run.Warnings
            .Where(warning => warning.Code == ParseWarnings.PictureBytesMissing)
            .Select(warning => warning.Location?.ObjectId)
            .ShouldBe(["Missing Left", "Missing Right"]);

        run.Media.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-03 OPEN-50 covers the dangling arm too: nothing paints a hidden frame, so a hidden
    /// picture whose <c>@r:embed</c> resolves to nothing costs the page nothing and is not
    /// reported.
    /// </summary>
    /// <remarks>
    /// The single rule in <see cref="MediaNormalisation.Apply"/> that decides this is the
    /// <c>Hidden</c> test standing <em>above</em> the switch on <c>Source</c>. Moving it below —
    /// which reads like a tidy-up, since the other arms each check something of their own — would
    /// turn a file's invisible broken relationship into a warning about the page, and no other
    /// assertion in this assembly would notice.
    /// </remarks>
    [Fact]
    public void A_hidden_dangling_frame_is_not_reported_at_all()
    {
        MediaPart absent = Png() with { Committed = false };

        MediaRunResult hidden = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [absent],
            [new PictureFrame("Hidden Missing", MediaPart.EmbedId(0)) { Hidden = true }]));

        hidden.MediaWarnings.ShouldBeEmpty();

        // The control: the same frame, visible, is W4106 — so the silence above is @hidden's doing
        // and not a fixture that failed to dangle.
        MediaRunResult shown = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [absent],
            [Embedded("Shown Missing")]));

        shown.Count(ParseWarnings.PictureBytesMissing).ShouldBe(1);
    }

    /// <summary>
    /// FS-01 §2.1's rule for a part only frames that do not print embed, over the arms a raster
    /// does not reach: a frame whose <c>clientData/@fPrintsWithSheet</c> is <c>0</c> is not painted,
    /// so nothing is said about its bytes — no <b>W4106</b> for a dangling embed, no <b>W4103</b> for
    /// a header that does not read, and no FS-12 §11.2 skip for an oversized one. The same frame
    /// printing earns each of the three, so every silence is the flag's doing.
    /// </summary>
    /// <remarks>
    /// Until RE-1253 this module tested <c>@hidden</c> alone and such a frame earned all three. The
    /// rule is one condition standing above the switch on <c>Source</c>, beside the hidden test
    /// <see cref="A_hidden_dangling_frame_is_not_reported_at_all"/> guards, and
    /// <see cref="MediaTranscodeTests"/>' rows drive a raster only — so narrowing the condition to
    /// the raster arm would leave every one of them green and only these rows red.
    /// </remarks>
    /// <param name="arm">What the frame's part would earn if it were opened for a printing frame.</param>
    [Theory]
    [InlineData("dangling")]
    [InlineData("unreadable")]
    [InlineData("oversized")]
    public void An_unprinted_frames_part_is_not_reported_in_any_arm(string arm)
    {
        (MediaPart part, string code) = arm switch
        {
            "dangling" => (Png() with { Committed = false }, ParseWarnings.PictureBytesMissing),
            "unreadable" => (Png([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]), ParseWarnings.MediaNotRendered),
            _ => (Png(ImageGuardFixtures.Png(ImageGuardFixtures.BombEdge, ImageGuardFixtures.BombEdge)), SecurityWarnings.ImagePixelsExceeded),
        };

        MediaRunResult unprinted = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [part],
            [Embedded("Unprinted Logo") with { PrintsWithSheet = false }]));

        unprinted.Warnings.ShouldBeEmpty();
        unprinted.Report.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_SEC_ImageGuard || entry.Id == Features.F_IMG_Transcode);
        unprinted.Media.ShouldBeEmpty();
        unprinted.ExitCode.ShouldBe(0);

        // The control: the same part under a frame that prints earns the code.
        MediaRun.Of(MediaPackages.Build(Sheet, [part], [Embedded("Printed Logo")])).Count(code).ShouldBe(1);
    }

    /// <summary>
    /// FS-12 §11.2 is a decision about a part's bytes, so two frames over one oversized payload
    /// share it: one <b>W8106</b> and one <c>F-SEC-image-guard</c> occurrence, against two lost
    /// pictures.
    /// </summary>
    [Fact]
    public void Two_frames_over_one_oversized_part_share_one_skip()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(ImageGuardFixtures.Png(ImageGuardFixtures.BombEdge, ImageGuardFixtures.BombEdge))],
            [Embedded("Bomb Left"), Embedded("Bomb Right")]));

        run.Count(SecurityWarnings.ImagePixelsExceeded).ShouldBe(1);
        run.Feature(Features.F_SEC_ImageGuard, FeatureStatus.Skipped).Count.ShouldBe(1);

        // And the page still loses two pictures, which is the other half of the split: the guard
        // fired once, the drawing lost twice. The two losses are layer 7's picture arm's to write
        // (RE-1248) — no stage this run reaches records a picture — so what this run can hold is
        // that neither frame has bytes to draw.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        run.Media.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-00 §3 R4: one container read twice gives one answer — the same keys in the same order,
    /// the same payloads, and the same warnings in the same order.
    /// </summary>
    /// <remarks>
    /// The <em>order</em> is asserted and not only the set, because the media table is what a
    /// back-end will enumerate to build FS-08 §3's image table, and an index assigned from an
    /// enumeration that moved between two runs of one input is a non-deterministic IR. The order a
    /// pass produces today is the document order of the first visible frame that admitted each
    /// part; it is a property of the dictionary this pass only ever adds to, and the second test
    /// below is what states it.
    /// </remarks>
    [Fact]
    public void One_container_read_twice_gives_one_answer()
    {
        byte[] container = MediaPackages.Build(
            Sheet,
            [Png(), Jpeg(ImageGuardFixtures.Jpeg(3, 2))],
            [Embedded("Logo", 0), Embedded("Photo", 1), new PictureFrame("Broken", "rIdMissing")]);

        MediaRunResult first = MediaRun.Of(container);
        MediaRunResult second = MediaRun.Of(container);

        first.Media.Select(static entry => entry.Key)
            .ShouldBe(second.Media.Select(static entry => entry.Key));

        first.Media.Select(static entry => MediaRun.Sha256(entry.Value.Bytes))
            .ShouldBe(second.Media.Select(static entry => MediaRun.Sha256(entry.Value.Bytes)));

        first.Warnings.Select(static warning => (warning.Code, warning.Message))
            .ShouldBe(second.Warnings.Select(static warning => (warning.Code, warning.Message)));
    }

    /// <summary>
    /// The media table enumerates in the document order of the frames that admitted each part —
    /// the only order that is a function of the input file.
    /// </summary>
    [Fact]
    public void The_media_table_enumerates_in_the_order_the_drawing_anchors_its_parts()
    {
        // The parts are numbered image1/image2 and the FRAMES quote them in the other order, so a
        // table keyed by part number and a table ordered by anchor disagree — which is what makes
        // this assertion able to fail.
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), Jpeg(ImageGuardFixtures.Jpeg(4, 4))],
            [Embedded("Photo First", 1), Embedded("Logo Second", 0)]));

        run.Media.Select(static entry => entry.Key)
            .ShouldBe(["xl/media/image2.jpg", "xl/media/image1.png"]);
    }

    private static Func<string, string?> Unset => static _ => null;

    private static Func<string, string?> Env(params (string Name, string Value)[] set)
    {
        Dictionary<string, string> lookup = set.ToDictionary(
            static entry => entry.Name,
            static entry => entry.Value,
            StringComparer.Ordinal);

        return name => lookup.TryGetValue(name, out string? value) ? value : null;
    }

    private static MediaPart Png(byte[]? bytes = null) =>
        new("xl/media/image1.png", "png", "image/png", bytes ?? ImageGuardFixtures.Png(1, 1));

    private static MediaPart Jpeg(byte[] bytes) =>
        new("xl/media/image2.jpg", "jpg", "image/jpeg", bytes);

    private static PictureFrame Embedded(string name, int part = 0) =>
        new(name, MediaPart.EmbedId(part));
}
