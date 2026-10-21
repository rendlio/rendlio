namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The two files this tool copies from the CLI-conformance suite are still copies.
/// </summary>
/// <remarks>
/// <para>Copying is deliberate and its reason is in each file's header: a release tool may not
/// reference a test project, and a ProjectReference from this lane into the engine tree would
/// couple the apps solution to the engine solution ([B2-OPEN-6]). What copying costs is drift, and
/// drift here is not cosmetic. The invocation vectors ARE the CLI seam — the gallery is meant to be
/// produced by the same invocations a real playground job produces, and a flag that moved in one
/// copy would quietly make the gallery something else. The validator is what decides whether a
/// report is publishable, and a copy that fell behind the schema's vocabulary would start passing
/// documents the conformance suite refuses.</para>
/// <para>Held by comparing what the compiler sees: documentation comments are stripped, so each
/// file is free to explain itself in its own words, and every line of code has to match.</para>
/// </remarks>
public sealed class SourceParityTests
{
    [Fact]
    public void The_copied_schema_validator_is_the_conformance_suites_validator()
    {
        string[] original = Code(LaneFiles.ConformanceValidator, "Rendlio.CliConformance.Tests");
        string[] copy = Code(LaneFiles.ToolValidator, "Rendlio.Playground.Samples");

        // Self-check: two empty files are identical.
        original.Length.ShouldBeGreaterThan(
            100,
            "the conformance validator has almost no code lines, so this compares nothing");

        copy.ShouldBe(
            original,
            "the tool's copy of JsonSchemaValidator has drifted from "
            + "apps/cli-conformance/Rendlio.CliConformance.Tests/JsonSchemaValidator.cs. Both are "
            + "copies of tests/Rendlio.Report.Tests/JsonSchemaValidator.cs and all three move "
            + "together when the schema's vocabulary grows.");
    }

    [Theory]
    [InlineData("C1")]
    [InlineData("C3")]
    public void The_copied_invocation_vector_is_the_conformance_matrix_vector(string row)
    {
        // The argument list itself, matched as text against the original file. Stronger than
        // comparing whole files — the conformance copy also carries C2, C1WithTimeout and C4, which
        // this tool has no use for — and precise about the thing that must not drift: the flags,
        // their order and their values.
        string vector = Vector(LaneFiles.ToolInvocations, row);

        vector.ShouldNotBeNullOrWhiteSpace();
        LaneFiles.ReadText(LaneFiles.ConformanceInvocations).ShouldContain(
            vector,
            Case.Sensitive,
            $"row {row}'s argument vector is not the one "
            + "apps/cli-conformance/Rendlio.CliConformance.Tests/Invocations.cs spells. The CLI "
            + "grammar is frozen and the conformance matrix is its executable definition, so a "
            + "gallery built with a different vector is not built the way a playground job is.");
    }

    [Fact]
    public void The_tool_produces_no_invocation_shape_it_does_not_need()
    {
        // C2 is --format pdfa and C4 is diagnose; the gallery serves a PDF, a report and
        // thumbnails, so neither has a caller here. A shape carried but never produced is a shape
        // nothing holds to the matrix.
        //
        // Code lines only. The file's own header explains which two shapes it leaves out and names
        // them, which is exactly the documentation this row wants to keep — searching the comments
        // for the word would fail on the sentence that says the word is absent.
        string source = string.Join('\n', Code(LaneFiles.ToolInvocations, "Rendlio.Playground.Samples"));

        source.ShouldNotContain("string[] C2(", Case.Sensitive);
        source.ShouldNotContain("string[] C4(", Case.Sensitive);
        source.ShouldNotContain("pdfa", Case.Sensitive);
        source.ShouldNotContain("diagnose", Case.Sensitive);
    }

    /// <summary>
    /// A file's code lines: documentation comments dropped, blank lines dropped, and the namespace
    /// normalised away so the two copies can live where they live.
    /// </summary>
    private static string[] Code(string path, string namespaceName) =>
        [
            .. LaneFiles.ReadText(path)
                .Split('\n')
                .Select(line => line.TrimEnd())
                .Where(line => line.Length > 0 && !line.TrimStart().StartsWith("///", StringComparison.Ordinal))
                .Select(line => line.Replace("namespace " + namespaceName + ";", "namespace <lane>;", StringComparison.Ordinal)),
        ];

    /// <summary>
    /// The argument-array literal of one invocation row, from its <c>[</c> to its <c>];</c>.
    /// </summary>
    private static string Vector(string path, string row)
    {
        string[] lines = [.. LaneFiles.ReadText(path).Split('\n')];

        int start = Array.FindIndex(
            lines,
            line => line.Contains("string[] " + row + "(", StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, $"{path} declares no {row}");

        int open = Array.FindIndex(lines, start, line => line.Trim() == "[");
        open.ShouldBeGreaterThan(-1, $"{row} in {path} is not an array literal");

        int close = Array.FindIndex(lines, open, line => line.Trim() == "];");
        close.ShouldBeGreaterThan(open, $"{row} in {path} has an unterminated array literal");

        return string.Join('\n', lines[open..(close + 1)]);
    }
}
