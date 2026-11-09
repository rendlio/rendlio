using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// AUDIT 6 of FS-01 §7's closing gate: <c>STY/numfmt-builtin-ids</c> was the one fixture of this
/// front that landed with part of its FS assertion set staged, and this file is the audit that the
/// staging is over.
/// </summary>
/// <remarks>
/// <para><b>What it was.</b> FS-01's fixture table gives the fixture a clause set whose rendered
/// half is FS-02 §16's — the built-in id → format-code table and the W2103 its reserved blocks earn
/// — and when this front landed, neither that table nor FS-01 §6.3's id → code step existed. The
/// deferral was confirmed on exactly that basis (maintainer decision: do not stub FS-02),
/// and this file held four tripwires pinning the unlanded state.</para>
/// <para><b>What happened.</b> RE-213 landed both halves: <see cref="BuiltInFormatCodes"/> publishes
/// §16's table and <see cref="StyleTableReader"/> runs §6.3's ladder over it, emitting FS-02's
/// W2103 once per fallback id and grading <c>F-NUM-builtin</c> <c>approximated</c>. The seven
/// rendered assertions the staging was waiting for are <see cref="XfResolutionFixtureTests"/>', the
/// fixture README lists them by name, and FS-01's own fixture-table row states what the completed
/// fixture reports.</para>
/// <para><b>Why the tripwires are gone rather than adjusted.</b> A tripwire that has fired is a
/// test asserting a falsehood, and three of these four asserted the seam was absent. What replaces
/// them is the closure, in three claims nothing else in the tree makes: FS-01's row and the run
/// agree (<see cref="XfResolutionFixtureTests"/> reads FS-02 §16 — nobody read FS-01's sentence),
/// every clause the README names is still a test that exists, and the W2103 the front emits is
/// FS-02's published row rather than a twin in FS-01's table. The last is the one with an ancestor
/// here: RE-278 is why it is worded as the split's invariant instead of as "not landed yet".</para>
/// </remarks>
public sealed partial class Fs01StagedFixtureClosureTests
{
    [Fact]
    public void FS_01_s_fixture_row_and_the_completed_run_agree()
    {
        // FS-01's row is the sentence a reader of *this* module is told the fixture reports, and it
        // was written while the rendered half was still someone else's to land. Two normative
        // documents drifting apart on one output is how OPEN-36 happened, so the row is read and
        // asserted rather than trusted — and read for its numbers, not grepped for its codes.
        string row = FixtureRow();
        Match declared = RowCounts().Match(row);

        declared.Success.ShouldBeTrue(
            "FS-01's STY/numfmt-builtin-ids row no longer states its counts in the shape this "
            + $"audit reads them from: re-read the row and re-derive them. Row: {row}");

        StyleRunResult run = Run();

        run.Count(NumberFormatWarnings.BuiltInApproximated).ShouldBe(
            Spelled(declared.Groups["warnings"].Value),
            "the W2103 count FS-01's fixture row states");
        run.Count(NumberFormatWarnings.BuiltInMachineComposed).ShouldBe(
            Spelled(declared.Groups["composed"].Value),
            "the W2112 count FS-01's fixture row states");
        run.Feature(Features.F_NUM_Builtin, FeatureStatus.Approximated).Count.ShouldBe(
            Spelled(declared.Groups["occurrences"].Value),
            "the F-NUM-builtin occurrence count FS-01's fixture row states");
        run.ExitCode.ShouldBe(
            int.Parse(declared.Groups["exit"].Value, CultureInfo.InvariantCulture),
            "the exit code FS-01's fixture row states");

        // The clause of the row that is FS-01 §6.3's own rather than §16's, and the one the fixture
        // exists to catch: an id taking a *substituted* code must not also be an id that names
        // nothing. Read off the row too, so a row that stopped claiming it stops being asserted
        // here at the same moment.
        row.ShouldContain("no W2001", Case.Sensitive);
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
    }

    [Fact]
    public void Every_assertion_the_fixture_README_names_still_exists()
    {
        // AUDIT 6's deliverable as an invariant rather than as a claim about one afternoon. The
        // README's numbered list *is* the fixture's clause set — it is what a later front reads to
        // know what is carried — and the only way the fixture can quietly go back to being staged
        // is for one of the tests it names to be renamed or deleted. Reflected rather than grepped:
        // a source scan would pass on a name that appears in a comment.
        string readme = Readme();
        IReadOnlyList<string> named =
        [
            .. ReadmeAssertion().Matches(readme).Select(static match => match.Groups["test"].Value),
        ];

        named.Count.ShouldBe(
            7,
            "the README lists the seven assertions FS-02 §16's rendered half is carried by");

        foreach (string name in named)
        {
            typeof(XfResolutionFixtureTests)
                .GetMethod(name, BindingFlags.Public | BindingFlags.Instance)
                .ShouldNotBeNull(
                    $"the README names {name} and XfResolutionFixtureTests has no such test: "
                    + "either it was renamed without the README, or a clause of "
                    + "STY/numfmt-builtin-ids is staged again");
        }

        // The prose this file used to assert was *current*, now asserted absent. A stale blocker is
        // worse than none — somebody checks the stated cause, finds it resolved, and concludes the
        // work is done — which is why the sentence that replaced it is asserted too.
        readme.ShouldNotContain(
            "that project is **empty**",
            Case.Sensitive,
            "the README still names the cause that expired when RE-213 landed");
        readme.ShouldContain("All seven assertions run today", Case.Sensitive);
    }

    [Fact]
    public void The_W2103_the_front_emits_is_FS_02s_row_and_FS_01s_table_holds_no_twin()
    {
        // What the tripwire this replaces was reaching for, and could not state (RE-278). FS-00 §8
        // gives W2100–W2199 to FS-02, so "W2103 has not reached ParseWarnings yet" was never going
        // to become false: the settled answer is that it never reaches it at all. The same
        // assertion is live as the split's invariant — FS-01's table holds no second wording of
        // FS-02's row — and it fails the day somebody adds one to stop threading the constant.
        // Both codes this front emits and does not own, for the same reason and with the same
        // consequence. W2112 joined W2103 when §16.3 landed; the invariant is per-code, so a third
        // would have to be added here deliberately rather than sliding in under one of these.
        string[] borrowed =
        [
            NumberFormatWarnings.BuiltInApproximated,
            NumberFormatWarnings.BuiltInMachineComposed,
        ];

        foreach (string code in borrowed)
        {
            ParseWarnings.Messages.Contains(code).ShouldBeFalse(
                $"FS-00 §8 gives W2100–W2199 to FS-02: a row for {code} in FS-01's table is a "
                + "second wording of FS-02's, and the two collide at composition");
        }

        StyleRunResult run = Run();

        foreach (string code in borrowed)
        {
            run.Count(code).ShouldBeGreaterThan(
                0,
                $"the fixture whose subject is the built-in id table raises no {code}");
        }

        foreach (ReportWarning warning in run.Warnings)
        {
            bool front = ParseWarnings.Messages.Contains(warning.Code);
            bool formats = borrowed.Contains(warning.Code, StringComparer.Ordinal);

            // Exclusive, both ways: a code neither table words is a literal somebody typed at a
            // call site, and a code both word is the twin the assertion above forbids.
            (front ^ formats).ShouldBeTrue(
                $"{warning.Code} is worded by {(front && formats ? "both tables" : "neither table")}");
        }
    }

    /// <summary>The fixture read the way the engine reads it, styles part and all.</summary>
    /// <returns>The run.</returns>
    private static StyleRunResult Run() =>
        StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.NumFmtBuiltInIds));

    /// <summary>The fixture's README, which is the artifact the clause set is listed in.</summary>
    /// <returns>The document.</returns>
    private static string Readme() => File.ReadAllText(Path.Combine(
        RepoPaths.Fixture(StyleFixtures.NumFmtBuiltInIds),
        "README.md"));

    /// <summary>FS-01's fixture-table row for the fixture, sliced whole out of the document.</summary>
    /// <returns>The row.</returns>
    private static string FixtureRow()
    {
        string document = File.ReadAllText(Path.Combine(
            RepoPaths.Root,
            "docs",
            "FS",
            "FS-01-parsing-model-styles.md"));

        return document
            .Split('\n')
            .Where(static line => line.StartsWith("| STY/numfmt-builtin-ids", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
    }

    /// <summary>
    /// The count FS-01's fixture rows spell with a word, as a number. A word this does not know is
    /// a re-read of the row rather than an assertion that quietly stops running.
    /// </summary>
    /// <param name="word">The word as the row spells it.</param>
    /// <returns>Its value.</returns>
    private static int Spelled(string word)
    {
        string[] words =
        [
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
            "eighteen", "nineteen", "twenty", "twenty-one", "twenty-two", "twenty-three",
            "twenty-four", "twenty-five", "twenty-six", "twenty-seven", "twenty-eight",
            "twenty-nine", "thirty",
        ];

        int value = Array.FindIndex(
            words,
            candidate => string.Equals(candidate, word, StringComparison.OrdinalIgnoreCase));

        value.ShouldBeGreaterThanOrEqualTo(
            0,
            $"FS-01's row spells a count '{word}', which this audit cannot read as a number");

        return value;
    }

    /// <summary>
    /// The four counts FS-01's fixture row states about the completed fixture: "Fourteen W2103
    /// warnings, twenty-two W2112 warnings, one <c>approximated</c> occurrence of
    /// <c>F-NUM-builtin</c>, exit 1."
    /// </summary>
    /// <remarks>
    /// The count group admits a hyphen because the W2112 count passed twenty when §16.3 landed and
    /// the row spells its numbers as words. A group that stopped at <c>[A-Za-z]+</c> would match
    /// "twenty" out of "twenty-two" and silently assert the wrong number.
    /// </remarks>
    [GeneratedRegex(
        @"(?<warnings>[A-Za-z-]+) W2103 warnings, (?<composed>[A-Za-z-]+) W2112 warnings, "
        + @"(?<occurrences>[A-Za-z-]+) `approximated` occurrence of `F-NUM-builtin`, exit (?<exit>[0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex RowCounts();

    /// <summary>
    /// An item of the README's <c>## Assertions</c> list, each of which opens with the name of the
    /// test that carries the clause.
    /// </summary>
    [GeneratedRegex(
        @"^[0-9]+\. `(?<test>[A-Za-z0-9_]+)`",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ReadmeAssertion();
}
