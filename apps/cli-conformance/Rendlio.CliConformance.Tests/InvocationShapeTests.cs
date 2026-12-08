namespace Rendlio.CliConformance.Tests;

/// <summary>
/// CONFORMANCE.md §1's command matrix, held to the argument vectors this suite actually runs.
/// </summary>
/// <remarks>
/// <para>§1 is the seam's premise: "These are the only invocation shapes the worker ever produces.
/// The suite executes each shape verbatim (paths substituted)." <see cref="Invocations"/> is a
/// hand-kept transcription of that table, and until this class existed nothing compared the two —
/// so §1 could gain a flag, lose one, or change <c>--max-memory</c> with all eighteen §2 rows
/// still green over the old vector. Measured, not supposed: with §1's C1 cell edited to
/// <c>--max-memory 4096</c> while the suite went on sending <c>3072</c>, the whole assembly passed.
/// </para>
/// <para>That is the failure this suite is least able to survive, because it is the one with no
/// behavioural backstop. A row that drifts from §2 changes what the binary is asked to do and
/// something usually goes red; a vector that drifts from §1 is still a valid command line, the
/// binary answers it happily, and every row keeps passing — while what swap day proves is an
/// invocation the worker (FS-16 §5 step 3) never makes.</para>
/// <para>The third hand-kept copy of a normative list, and held the same way as the other two:
/// §2's row ids anchor <c>RealLegRosterTests.KnownRowTraits</c>, apps-ci.yml's row filter anchors
/// the trait vocabulary, and §1's matrix anchors these vectors.</para>
/// <para><c>Row</c> trait <c>doc</c>, with the rest of the document's own cross-references: the
/// comparison reads a file and a constant, so it says the same thing on every binary and the real
/// leg is right to leave it out of its filter.</para>
/// </remarks>
[Trait("Row", "doc")]
public sealed class InvocationShapeTests
{
    /// <summary>
    /// The placeholders §1 writes, and the concrete arguments this suite substitutes for them.
    /// </summary>
    /// <remarks>
    /// Token-exact and distinctive on purpose. A token is a placeholder when it <em>starts</em> with
    /// <c>{</c>, which is what keeps <c>thumb-{page}.png</c> out of it: <c>{page}</c> is C3's
    /// literal <c>--png-pattern</c> value, passed through to the binary unchanged, not something the
    /// suite fills in.
    /// </remarks>
    private static readonly (string Placeholder, string Substitute)[] Substitutions =
    [
        ("{in}.xlsx", Input),
        ("{out}.pdf", Output),
        ("{report}.json", Report),
        ("{thumbs}/", Thumbnails),
        ("{selection}", Selection),
    ];

    /// <summary>
    /// The arguments both sides are built with. Never opened, never written — the comparison is
    /// between two argument vectors, so these only have to be distinctive and stable. Absolute and
    /// POSIX-shaped so the expected vector reads the same on either CI leg.
    /// </summary>
    private const string Input = "/conformance/in.xlsx";

    /// <inheritdoc cref="Input"/>
    private const string Output = "/conformance/out.pdf";

    /// <inheritdoc cref="Input"/>
    private const string Report = "/conformance/report.json";

    /// <inheritdoc cref="Input"/>
    private const string Thumbnails = "/conformance/thumbs";

    /// <summary>
    /// C3's <c>--pages</c> value, which is a value and not a literal: FS-10 OPEN-10 refuses a
    /// selection naming a page the document has not got, so §1's cell writes the placeholder and
    /// every caller fills it from the C1 report's page count
    /// (<see cref="Invocations.ThumbnailPages"/>).
    /// </summary>
    /// <remarks>
    /// The two-page answer rather than the three-page one, so the substitute is a selection this
    /// comparison could not have produced by leaving the old literal in place.
    /// </remarks>
    private const string Selection = "1-2";

    /// <summary>
    /// The <see cref="Invocations"/> member each §1 shape is implemented by, built with the
    /// substitute paths above so the two sides are comparable token for token.
    /// </summary>
    private static readonly Dictionary<string, string[]> Implemented = new(StringComparer.Ordinal)
    {
        ["C1"] = Invocations.C1(Input, Output, Report),
        ["C2"] = Invocations.C2(Input, Output, Report),
        ["C3"] = Invocations.C3(Input, Thumbnails, Selection),
        ["C4"] = Invocations.C4(Input, Report),
    };

    [Theory]
    [InlineData("C1")]
    [InlineData("C2")]
    [InlineData("C3")]
    [InlineData("C4")]
    public void The_argument_vector_this_suite_runs_is_the_one_section_1_spells(string shape)
    {
        ConformanceDocument.CommandShape row = Row(shape);

        Declared(row).ShouldBe(
            Implemented[shape],
            $"Invocations.{shape} and CONFORMANCE.md §1's {shape} cell have diverged. §1 says the "
            + "suite executes each shape verbatim, and it is the worker's own command line "
            + "(FS-16 §5) — so a vector that drifts from it leaves every row green while proving "
            + "an invocation the worker never makes. Change both, in one diff.");
    }

    [Theory]
    [InlineData(1, "1-1")]
    [InlineData(2, "1-2")]
    [InlineData(3, "1-3")]
    [InlineData(4, "1-3")]
    [InlineData(400, "1-3")]
    public void C3_selects_the_first_three_pages_or_every_page_when_the_document_has_fewer(
        int pageCount,
        string expected)
    {
        // The rule §1's `{selection}` placeholder stands for, and the reason the cell is no longer
        // the literal `1-3`: FS-10 OPEN-10's shipped fallback refuses a selection naming a page the
        // document has not got — exit 3, nothing written — so a fixed `1-3` produces no thumbnail
        // at all for any document under three pages. Row T3 runs the clamped vector against the
        // binary and row T16 runs an unclamped one; this is the arithmetic between them, and it is
        // here because it is a property of the shape rather than of either row's fixture.
        Invocations.ThumbnailPages(pageCount).ShouldBe(expected);
    }

    [Fact]
    public void C3_has_no_selection_for_a_document_with_no_page()
    {
        // FS-16 §5 runs step 5 only after a convert that succeeded, and FS-10 OPEN-19 refuses a
        // workbook that paginates to nothing — so zero is a page count no C3 caller can reach, and
        // a clamp that answered `1-0` would send a malformed selection rather than say so.
        Should.Throw<ArgumentOutOfRangeException>(() => Invocations.ThumbnailPages(0));
    }

    [Fact]
    public void Section_1_declares_exactly_the_shapes_this_suite_implements()
    {
        // Both directions, because either half alone leaves a hole the theory above cannot see: a
        // fifth shape added to §1 would have no Invocations member and no [InlineData], and a shape
        // deleted from §1 would leave a member the worker no longer produces still under test.
        string[] declared =
            [.. ConformanceDocument.CommandMatrix().Select(static row => row.Id).Order(StringComparer.Ordinal)];

        declared.ShouldNotBeEmpty(
            "§1's command matrix parsed to no shapes at all, so every comparison in this class "
            + "would hold vacuously. Check the table's shape before trusting a green here.");

        declared.ShouldBe(
            [.. Implemented.Keys.Order(StringComparer.Ordinal)],
            "CONFORMANCE.md §1's invocation shapes and the Invocations members this suite runs have "
            + "diverged. A shape §1 declares with nothing implementing it is a worker invocation "
            + "nothing conforms; a member §1 no longer declares is a shape the worker stopped "
            + "producing.");
    }

    [Fact]
    public void Every_shape_in_section_1_runs_in_the_environment_this_suite_sets()
    {
        // The matrix's other implemented column. CliUnderTest.Run sets the sandbox variable on
        // every invocation because all four Env cells ask for it — a default, not a per-shape
        // decision — so a shape that came to want a different environment would be run in the
        // wrong one by every row that used it, silently.
        string expected = $"`{CliUnderTest.SandboxVariable}={CliUnderTest.SandboxValue}`";

        foreach (ConformanceDocument.CommandShape row in ConformanceDocument.CommandMatrix())
        {
            row.Environment.ShouldBe(
                expected,
                $"§1 runs shape {row.Id} with '{row.Environment}', but CliUnderTest.Run sets "
                + $"{CliUnderTest.SandboxVariable}={CliUnderTest.SandboxValue} on every invocation "
                + "and nothing else. A shape needing its own environment needs a parameter, not a "
                + "default that happens to match three cells out of four.");
        }
    }

    /// <summary>One §1 row, by id.</summary>
    /// <param name="shape">The shape id.</param>
    /// <returns>The row.</returns>
    private static ConformanceDocument.CommandShape Row(string shape) =>
        ConformanceDocument.CommandMatrix()
            .Where(row => string.Equals(row.Id, shape, StringComparison.Ordinal))
            .ToArray()
            .ShouldHaveSingleItem($"§1's command matrix should carry exactly one '{shape}' row.");

    /// <summary>
    /// The argument vector a §1 Invocation cell spells, with the placeholders substituted.
    /// </summary>
    /// <remarks>
    /// Two cell forms, both of which the table uses. A full command line in one code span
    /// (<c>C1</c>, <c>C3</c>, <c>C4</c>), and "<c>C1 + `--format pdfa`</c>" (<c>C2</c>) — a base
    /// shape plus extra tokens, which is exactly how <c>Invocations.C2</c> is written, so resolving
    /// it through the same base is what keeps the comparison honest rather than restating C1.
    /// </remarks>
    /// <param name="row">The §1 row.</param>
    /// <returns>The argument vector, as the suite would pass it.</returns>
    private static string[] Declared(ConformanceDocument.CommandShape row)
    {
        string cell = row.Invocation;
        string[] spans = CodeSpans(cell);

        spans.ShouldNotBeEmpty(
            $"§1's {row.Id} cell carries no `code span`, so there is no command line in it to "
            + "compare. The Invocation column is machine-read; keep the command in backticks.");

        string[] tokens = [.. spans.SelectMany(Tokenise).Select(token => Substitute(row.Id, token))];

        // "Cn + `…`": the cell names its base before the span, so the vector is that base's plus
        // these. Anything else before the first span is unexpected and says so rather than being
        // dropped — a cell this reader silently mis-parsed is worse than one it refuses.
        string prefix = cell[..cell.IndexOf('`', StringComparison.Ordinal)].Trim();
        if (prefix.Length == 0)
        {
            // A full command line: FS-10 §1 names the command `rendlio`, and the suite invokes the
            // binary by path, so argv[0] is not part of the vector any row passes.
            tokens.Length.ShouldBeGreaterThan(0);
            tokens[0].ShouldBe(
                "rendlio",
                $"§1's {row.Id} command line does not start with `rendlio`, which FS-10 §1 names as "
                + "the command.");
            return [.. tokens.Skip(1)];
        }

        prefix.ShouldEndWith(
            "+",
            Case.Sensitive,
            $"§1's {row.Id} cell reads '{prefix}' before its code span. This reader knows a full "
            + "command line and \"Cn + `…`\"; a third form needs teaching here rather than "
            + "guessing.");

        string baseShape = prefix[..^1].Trim();
        ConformanceDocument.IsShapeId(baseShape).ShouldBeTrue(
            $"§1's {row.Id} cell builds on '{baseShape}', which is not a shape id.");

        return [.. Declared(Row(baseShape)), .. tokens];
    }

    /// <summary>The contents of every <c>`backtick`</c> span in a cell, in order.</summary>
    /// <param name="cell">The cell text.</param>
    /// <returns>The span contents, without the backticks.</returns>
    private static string[] CodeSpans(string cell)
    {
        var spans = new List<string>();

        for (int at = cell.IndexOf('`', StringComparison.Ordinal); at >= 0;)
        {
            int close = cell.IndexOf('`', at + 1);
            if (close < 0)
            {
                break;
            }

            spans.Add(cell[(at + 1)..close]);
            at = cell.IndexOf('`', close + 1);
        }

        return [.. spans];
    }

    /// <summary>
    /// A command line split into arguments the way a shell would: on whitespace, with a
    /// double-quoted run staying one argument and losing its quotes.
    /// </summary>
    /// <remarks>
    /// The quoting matters for exactly one token — C3's <c>--png-pattern "thumb-{page}.png"</c> —
    /// and it has to be undone rather than kept, because <c>ProcessStartInfo.ArgumentList</c> takes
    /// the argument's value and quotes it itself. A comparison against the raw cell text would fail
    /// on a difference that is the shell's, not the contract's.
    /// </remarks>
    /// <param name="commandLine">One code span's contents.</param>
    /// <returns>The arguments.</returns>
    private static string[] Tokenise(string commandLine)
    {
        var arguments = new List<string>();
        var current = new System.Text.StringBuilder();
        bool quoted = false;
        bool started = false;

        foreach (char character in commandLine)
        {
            if (character == '"')
            {
                quoted = !quoted;
                started = true;
                continue;
            }

            if (!quoted && char.IsWhiteSpace(character))
            {
                if (started)
                {
                    arguments.Add(current.ToString());
                    current.Clear();
                    started = false;
                }

                continue;
            }

            current.Append(character);
            started = true;
        }

        if (started)
        {
            arguments.Add(current.ToString());
        }

        return [.. arguments];
    }

    /// <summary>
    /// One token with its placeholder resolved, or the token unchanged when it is not one.
    /// </summary>
    /// <param name="shape">The shape id, for the failure message.</param>
    /// <param name="token">An argument from the cell.</param>
    /// <returns>The argument this suite would pass.</returns>
    private static string Substitute(string shape, string token)
    {
        if (!token.StartsWith('{'))
        {
            return token;
        }

        (string Placeholder, string Substitute)[] matching =
            [.. Substitutions.Where(entry => string.Equals(entry.Placeholder, token, StringComparison.Ordinal))];

        matching.ShouldHaveSingleItem(
            $"§1's {shape} cell has a placeholder '{token}' this comparison does not know how to "
            + "fill in, so it cannot say whether the suite runs that shape. Add it to "
            + "InvocationShapeTests.Substitutions with the argument the rows pass for it. Known: "
            + $"{string.Join(", ", Substitutions.Select(entry => entry.Placeholder))}.");

        return matching[0].Substitute;
    }
}
