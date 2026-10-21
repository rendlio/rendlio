using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// Nothing produced by the contract stub is ever shown as real output on the public site.
/// </summary>
/// <remarks>
/// <para>The plan's own words: "placeholder gallery marked as such — never shown as real output on
/// the public site before swap day; coordinate the flip with B1". Two things have to be true for
/// that to hold in practice. The marking has to be ON by default, because the way it gets lost is
/// an unset environment variable rather than a decision. And a claim that the binary is the real
/// one has to be CHECKED, because a release engineer passing <c>--kind real</c> at the wrong moment
/// is exactly the swap-day mistake this is here to catch.</para>
/// <para>The marker is text in the <c>description</c> each entry already has, never a new member:
/// B1 mocked FS-16 §3.3's shape from the FS text (FS-17 Open decision 1), and a field the island
/// did not expect would be a contract change dressed up as a warning.</para>
/// </remarks>
public sealed class PlaceholderMarkingTests
{
    [Fact]
    public void An_unset_kind_marks_the_gallery()
    {
        // The default is the conservative one. This is the case that actually happens: a pipeline
        // that forgot to pass the flag must produce a MARKED gallery, not an unmarked one.
        CliKinds.Parse(null).ShouldBe(CliKind.Stub);
        CliKinds.Parse(string.Empty).ShouldBe(CliKind.Stub);
    }

    [Fact]
    public void A_stub_built_gallery_says_so_in_every_description()
    {
        using var scratch = ScratchDirectory.For("marking-stub");
        using JsonDocument body = Generate(scratch.Child("out"), CliKind.Stub);

        JsonElement[] samples = [.. body.RootElement.GetProperty("samples").EnumerateArray()];
        samples.Length.ShouldBe(SampleSet.All.Count);

        foreach (JsonElement sample in samples)
        {
            string description = sample.GetProperty("description").GetString().ShouldNotBeNull();

            // "PLACEHOLDER" specifically: the playground-api suite searches the served document for
            // that word, and so does its README row. Losing it here would silently disarm both.
            description.ShouldContain("PLACEHOLDER", Case.Sensitive);
            description.ShouldStartWith(GalleryDocument.PlaceholderMarker, Case.Sensitive);
            description.ShouldContain("not a real conversion", Case.Sensitive);
            description.ShouldContain("before swap day", Case.Sensitive);
        }
    }

    [Fact]
    public void The_marker_is_prose_and_not_a_member_of_the_document()
    {
        using var scratch = ScratchDirectory.For("marking-shape");
        using JsonDocument body = Generate(scratch.Child("out"), CliKind.Stub);

        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["samples"],
            "a top-level member beside `samples` is an FS-16 §3.3 change, and B1 mocked that shape "
            + "from the FS text — a `placeholder` flag would be a contract change dressed up as a "
            + "warning.");

        foreach (JsonElement sample in body.RootElement.GetProperty("samples").EnumerateArray())
        {
            sample.TryGetProperty("placeholder", out _).ShouldBeFalse();
            sample.EnumerateObject().Count().ShouldBe(6);
        }
    }

    [Fact]
    public void Claiming_the_real_engine_against_the_stub_is_refused()
    {
        // The one that matters. `--kind real` is a claim about the binary; the stub declares itself
        // in the report's free-form options echo (FS-10 §7 leaves that object free-form, which is
        // what makes the declaration the stub's own honesty rather than a field of the contract).
        // So the claim is checked, and an unmarked stub gallery cannot be produced by mistake.
        if (!string.Equals(LaneFiles.CliKind, CliKinds.StubName, StringComparison.Ordinal))
        {
            // Against a real binary there is nothing to refuse, and asserting a refusal would be
            // asserting stub behaviour. The row below is the one that still holds either way.
            return;
        }

        using var scratch = ScratchDirectory.For("marking-real");

        SampleGenerationException thrown = Should.Throw<SampleGenerationException>(
            () => Generate(scratch.Child("out"), CliKind.Real));

        thrown.Message.ShouldContain("contract stub");
        thrown.Message.ShouldContain("placeholder marking");

        // And nothing was published: the tool stages and only moves the tree into place once every
        // sample has passed, so a refusal leaves no half-built gallery for an upload step to find.
        Directory.Exists(scratch.Child("out")).ShouldBeFalse(
            "a refused run left an output directory behind");
    }

    [Fact]
    public void The_only_kinds_are_the_two_the_conformance_seam_uses()
    {
        // CLI_UNDER_TEST_KIND is the lane's existing seam and takes `stub` or `real`. A third
        // spelling reaching this tool would be a silent third behaviour.
        CliKinds.Parse(CliKinds.StubName).ShouldBe(CliKind.Stub);
        CliKinds.Parse(CliKinds.RealName).ShouldBe(CliKind.Real);

        Should.Throw<ArgumentException>(() => CliKinds.Parse("REAL"))
            .Message.ShouldContain(CliKinds.EnvironmentVariable);
        Should.Throw<ArgumentException>(() => CliKinds.Parse("production"));
    }

    private static JsonDocument Generate(string output, CliKind kind)
    {
        SampleGeneration.Outcome outcome = SampleGeneration.Run(
            new SampleGeneration.Request(
                LaneFiles.CliUnderTest,
                kind,
                LaneFiles.Fixtures,
                LaneFiles.ReportSchema,
                output,
                new Uri(GeneratedGallery.AssetBase)),
            TextWriter.Null);

        return JsonDocument.Parse(File.ReadAllBytes(outcome.GalleryPath!));
    }
}
