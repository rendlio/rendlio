namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The one mistake this tool can make that is not recoverable: being pointed at the wrong directory.
/// </summary>
/// <remarks>
/// <para>A run DELETES its output directory before moving the staged tree into place, so
/// <c>--out .</c> from a checkout is a recursive delete of the checkout. The refusal happens before
/// anything is created or removed, which is what lets these rows name real directories — the
/// working directory and the repository — without touching them.</para>
/// <para>The negative control is every other row in this suite: they all generate into a scratch
/// directory and succeed, so "the guard refuses ordinary output" would redden the whole assembly
/// rather than hide here.</para>
/// </remarks>
public sealed class OutputSafetyTests
{
    [Fact]
    public void The_working_directory_is_refused()
    {
        // `--out .` is the shape that reads as harmless and is not. Under `dotnet test` the working
        // directory is this assembly's own output directory, so the row is real and costs nothing.
        SampleGenerationException thrown = Should.Throw<SampleGenerationException>(
            () => Generate(Directory.GetCurrentDirectory()));

        thrown.Message.ShouldContain("the working directory");
        thrown.Message.ShouldContain("DELETES");
    }

    [Fact]
    public void The_repository_root_is_refused_and_the_message_gives_both_reasons()
    {
        // `--out .` from the repository root would delete the run's own inputs on the way to
        // converting them — and, since this assembly runs from inside the tree, the working
        // directory too. Both, in one message: a guard that stopped at whichever check came first
        // would report half of why the answer is no.
        SampleGenerationException thrown = Should.Throw<SampleGenerationException>(
            () => Generate(LaneFiles.Root));

        thrown.Message.ShouldContain("the working directory");
        thrown.Message.ShouldContain("the fixtures this run reads");
    }

    [Fact]
    public void The_fixtures_directory_itself_is_refused()
    {
        // The row that isolates the fixtures check: this directory does NOT contain the working
        // directory (the test binary runs from under tests/), so only one reason can fire. It is
        // also equality rather than containment — a guard written with a strict prefix test would
        // let this one through, and it is the same delete.
        SampleGenerationException thrown = Should.Throw<SampleGenerationException>(
            () => Generate(LaneFiles.Fixtures));

        thrown.Message.ShouldContain("the fixtures this run reads");
        thrown.Message.ShouldNotContain("the working directory");
    }

    [Fact]
    public void A_filesystem_root_is_refused()
    {
        string root = Path.GetPathRoot(Path.GetFullPath(LaneFiles.Root)).ShouldNotBeNull();

        Should.Throw<SampleGenerationException>(() => Generate(root))
            .Message.ShouldContain("filesystem root");
    }

    [Fact]
    public void A_trailing_separator_does_not_get_a_directory_past_the_guard()
    {
        // Path.GetFullPath keeps a trailing separator, so a guard comparing raw strings would miss
        // `--out ./` where it caught `--out .`. Program normalises before it builds the request and
        // the guard normalises again; this is what says the second one is not decoration.
        Should.Throw<SampleGenerationException>(
                () => Generate(Directory.GetCurrentDirectory() + Path.DirectorySeparatorChar))
            .Message.ShouldContain("the working directory");
    }

    private static void Generate(string output) =>
        SampleGeneration.Run(
            new SampleGeneration.Request(
                LaneFiles.CliUnderTest,
                CliKind.Stub,
                LaneFiles.Fixtures,
                LaneFiles.ReportSchema,
                output,
                AssetBase: null),
            TextWriter.Null);
}
