namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The two files this tool copies from the CLI-conformance suite are still copies — and the one
/// call site that decides whether the copy is used.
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
/// <para>One row reads a THIRD file — <c>SampleGeneration.cs</c>, which is nobody's copy — for
/// the reason the others are here at all. A helper that stays in parity and is then not called is
/// the same drift with none of the evidence, and C3's clamped <c>--pages</c> is exactly that case:
/// the stub paginates every fixture to three pages, so the clamp is a no-op on the only leg CI
/// runs and no behavioural row in this lane can see the argument at all.</para>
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

    [Theory]
    [InlineData("internal const int ThumbnailPageLimit")]
    [InlineData("internal static string ThumbnailPages(")]
    public void The_copied_thumbnail_selection_rule_is_the_conformance_suites_rule(string declaration)
    {
        // Row C3's other half, and a copy for the same reason its vector is one. FS-10 OPEN-10's
        // shipped fallback refuses a `--pages` selection naming a page the document has not got, so
        // clamping the selection to the C1 report's page count is part of how a C3 caller invokes
        // the CLI rather than a convenience of this tool — CONFORMANCE.md §1 states it as the rule
        // for the shape. A ceiling that drifted here would change what the gallery shows with
        // nothing going red: every sample of three pages or more looks identical either way.
        string copy = Declaration(LaneFiles.ToolInvocations, declaration);

        copy.ShouldBe(
            Declaration(LaneFiles.ConformanceInvocations, declaration),
            $"'{declaration}' has drifted from "
            + "apps/cli-conformance/Rendlio.CliConformance.Tests/Invocations.cs. The clamp is part "
            + "of CONFORMANCE.md §1's C3 shape, so a gallery built with a different one is not "
            + "built the way a playground job is.");
    }

    [Fact]
    public void The_generator_asks_ThumbnailPages_for_C3s_selection_rather_than_spelling_one()
    {
        // The one C3 argument nothing in this lane can observe. The row above pins the clamp's TEXT
        // across the two copies and InvocationShapeTests pins what it computes, but neither asks
        // whether the generator CALLS it — and a literal "1-3" in its place leaves all of this
        // suite green: the stub paginates every fixture to three pages (apps/stub-cli/Program.cs,
        // `documentPages`), so on the only leg CI runs the clamp and the literal are the same
        // string. What the literal breaks is `--kind real`, which runs nowhere: FS-10 OPEN-10
        // refuses a selection past the end of the document, so C3 exits 3 and writes nothing for
        // every workbook under three pages — `timesheet-wide.xlsx`, which this gallery ships, is
        // one page. Hence text, and hence here: the other two C3 callers are pinned by rows that
        // run (the worker's by its vector assertion, the conformance suite's by T3 on the real
        // leg), and this is the odd one out.
        string call = Call(LaneFiles.ToolGeneration, "Invocations.C3(");

        call.ShouldContain(
            "Invocations.ThumbnailPages(",
            Case.Sensitive,
            "SampleGeneration spells row C3's --pages selection itself instead of asking "
            + "Invocations.ThumbnailPages for it. The selection has to be computed from the page "
            + "count the C1 report has just given, because FS-10 OPEN-10 refuses one naming a page "
            + "the document has not got — and no other row in this lane can see it, because the "
            + "stub paginates every fixture to three pages and the clamp is a no-op against it. "
            + $"The call reads: {call}");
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
    /// One member's code, from the line its <paramref name="signature"/> is on to the line that
    /// ends it — the statement's own <c>;</c>, or the closing brace at member indentation.
    /// </summary>
    /// <remarks>
    /// Trailing whitespace is dropped and nothing else is: the two copies are compared as the
    /// compiler would see them, so a renamed parameter or a changed ceiling is a difference and a
    /// reflowed doc comment above the member is not (it is not in the slice at all).
    /// </remarks>
    private static string Declaration(string path, string signature)
    {
        string[] lines = [.. LaneFiles.ReadText(path).Split('\n').Select(static line => line.TrimEnd())];

        int start = Array.FindIndex(lines, line => line.Contains(signature, StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, $"{path} declares no '{signature}'");

        int end = lines[start].EndsWith(';')
            ? start
            : Array.FindIndex(lines, start, static line => line == "    }");

        end.ShouldBeGreaterThanOrEqualTo(start, $"'{signature}' in {path} is unterminated");
        return string.Join('\n', lines[start..(end + 1)]);
    }

    /// <summary>
    /// The argument list of the file's one call to <paramref name="signature"/>, from the opening
    /// parenthesis to the one that balances it.
    /// </summary>
    /// <remarks>
    /// Parenthesis-balanced text and not a parse, so a string literal containing an unbalanced
    /// <c>(</c> would fool it — there is none in this file, and the row that reads it says out loud
    /// which argument it is looking for. The single-call-site check is the part that matters: a
    /// second, unpinned call would otherwise be invisible to the assertion.
    /// </remarks>
    /// <param name="path">The absolute path.</param>
    /// <param name="signature">The call's text up to and including its <c>(</c>.</param>
    /// <returns>The call text, <paramref name="signature"/> included.</returns>
    private static string Call(string path, string signature)
    {
        string source = LaneFiles.ReadText(path);

        int start = source.IndexOf(signature, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, $"{path} never calls '{signature}'");
        source.IndexOf(signature, start + 1, StringComparison.Ordinal).ShouldBe(
            -1,
            $"{path} calls '{signature}' more than once, so pinning one argument of the first call "
            + "says nothing about the others. Pin them all, or give the row the call it means.");

        int depth = 0;
        for (int index = start + signature.Length - 1; index < source.Length; index++)
        {
            depth += source[index] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth == 0)
            {
                return source[start..(index + 1)];
            }
        }

        throw new ShouldAssertException($"'{signature}' in {path} has an unbalanced argument list");
    }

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
