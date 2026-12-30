using System.Globalization;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The half of <c>NUM/builtins</c> the shared driver cannot carry: what each cell's <b>id</b> means.
/// </summary>
/// <remarks>
/// <para><b>Why this file exists at all.</b> <see cref="ExpectedStringsFixtureTests"/> is a
/// <em>code</em>-driven harness — a case names a format code, and the engine compiles and formats
/// it. That is the whole of what FS-02 §1's leaf library can be asked, and it is what the fixture's
/// <c>expected-strings.json</c> asserts: each of §16's codes rendering its probe. But the fixture's
/// subject is the <b>id → code</b> step in front of that, and the driver never sees an id. This
/// file is that step, over the fixture's own cell list.</para>
/// <para><b>The double entry.</b> <c>NumFixtures</c> lives in <c>Rendlio.Harness</c>, which
/// references no engine project on purpose, so its transcription of §16's codes and
/// <see cref="BuiltInFormatCodes.Pinned"/> are two independent copies. Neither is checked against
/// the other anywhere else, and <see cref="BuiltInFormatCodesTests"/> checks the engine's against
/// the FS text — so the three agreeing is a fact about the transcription rather than a list
/// equalling itself.</para>
/// <para><b>What is deliberately NOT here.</b> W2103 and the <c>F-NUM-builtin</c> grading. §16 puts
/// that emitter at id → code resolution, which FS-02 §5's carrier table places upstream of
/// <c>Compile</c> — in <c>Rendlio.Ooxml</c>'s style read — so this module produces no diagnostic for
/// a fallback id and every case of the fixture is silent at this tier. The report half of the
/// fixture is <c>NumBuiltinsFixtureTests</c>, against the real emitter.</para>
/// </remarks>
public sealed class BuiltinsFixtureTests
{
    /// <summary>The ids §16's implicit range covers, which rows 1–50 of the fixture sweep.</summary>
    private const int ImplicitIdCount = 50;

    /// <summary>
    /// The eight ids §16 prints a two-section code for, and the four of them whose second section
    /// carries <c>[Red]</c> — §16's table read as two lists.
    /// </summary>
    private static readonly int[] TwoSectionIds = [5, 6, 7, 8, 37, 38, 39, 40];

    private static readonly int[] RedSecondSectionIds = [6, 8, 38, 40];

    /// <summary>
    /// Every id §16 accounts for with an <b>alias</b> rather than a printed row: the reserved
    /// CJK/Thai blocks 23–36 and 50–58. Spelled from §16.2's ranges rather than derived from
    /// <see cref="BuiltInFormatCodes.Resolve"/>, which is the thing under test three assertions
    /// down.
    /// </summary>
    /// <remarks>
    /// Ids 41–44 were here until RE-777 and are not any more: §16 pins the accounting codes for
    /// them now, so they are printed rows like any other and an entry here would assert they still
    /// raise W2103.
    /// </remarks>
    private static readonly int[] FallbackIds =
    [
        .. Enumerable.Range(23, 14),
        .. Enumerable.Range(50, 9),
    ];

    [Fact]
    public void Every_cells_code_is_the_one_the_ladder_resolves_its_id_to()
    {
        // The fixture's central claim, and the reason its cells carry a code at all: a cell's code
        // is not something the workbook says — the workbook says an id — it is what FS-01 §6.3's
        // ladder answers for that id over this workbook's own numFmts. Run through the real ladder,
        // including BuiltinOverrides, so the overridden cell is covered by the same sentence as the
        // fifty-two implicit ones rather than by an exception to it.
        foreach (NumBuiltinCase one in NumFixtures.BuiltinCases)
        {
            BuiltInFormatCodes.Resolve(NumFixtures.BuiltinOverrides, one.Id).Code.ShouldBe(
                one.Cell.Code,
                customMessage: $"id {Invariant(one.Id)}: the fixture writes '{one.Cell.Code}' and "
                    + "the ladder resolves it to something else — one of the two transcriptions of "
                    + "FS-02 §16 moved.");
        }
    }

    [Fact]
    public void Rows_1_to_50_sweep_the_implicit_ids_0_to_49_in_order()
    {
        // §16 opens with "ids 0–49 are implicit (no numFmt element): a workbook may use them
        // without declaring them", and the fixture's row is "every id 0–49 renders per §16". Both
        // directions in one comparison: a missing id is an id nothing renders, and a repeat inside
        // the sweep would make the count agree while the coverage did not.
        NumFixtures.BuiltinCases.Count.ShouldBeGreaterThan(ImplicitIdCount);
        NumFixtures.BuiltinCases.Take(ImplicitIdCount).Select(static one => one.Id).ShouldBe(
            Enumerable.Range(0, ImplicitIdCount));

        // And the sweep is the workbook's, not just the list's: cell A(n+1) is id n.
        for (int index = 0; index < ImplicitIdCount; index++)
        {
            NumFixtures.CellReference(index).ShouldBe("A" + Invariant(index + 1));
        }
    }

    [Fact]
    public void The_declared_numFmt_wins_over_the_fallback_its_id_would_take()
    {
        // §16's closing sentence — "a workbook that redefines a built-in id via an explicit numFmt
        // element wins over this table" — as a property of this workbook. The id is a reserved one,
        // so the override displaces a *fallback* rather than a pinned code, which is the arm that
        // also silences W2103.
        (int id, string code) = NumFixtures.BuiltinOverrides.Single();

        BuiltInFormatCodes.Resolve(null, id).Origin.ShouldBe(NumberFormatOrigin.Approximated);
        BuiltInFormatCodes.Resolve(NumFixtures.BuiltinOverrides, id).ShouldBe(
            new EffectiveNumberFormat(id, code, NumberFormatOrigin.Custom));

        // The declared code is nothing §16 gives that id, so a reader that ignored the numFmts
        // element could not accidentally agree with the fixture.
        code.ShouldNotBe(BuiltInFormatCodes.ReservedDateFallback);
        BuiltInFormatCodes.Pinned.Values.ShouldNotContain(code);
    }

    [Fact]
    public void Only_the_fallback_ids_the_fixture_uses_are_approximated()
    {
        // The partition FS-02's fixture row states — "the 36 printed ids against their code
        // strings, and the 14 aliased ids against §16.2's aliases" — over the ids this workbook
        // actually references, and both ways round. An id that quietly gained a pinned code would
        // stop being approximated; one that lost its row would start.
        foreach (int id in ReferencedIds())
        {
            NumberFormatOrigin expected = NumFixtures.BuiltinOverrides.ContainsKey(id)
                ? NumberFormatOrigin.Custom
                : FallbackIds.Contains(id)
                    ? NumberFormatOrigin.Approximated
                    : NumberFormatOrigin.BuiltIn;

            BuiltInFormatCodes.Resolve(NumFixtures.BuiltinOverrides, id).Origin.ShouldBe(
                expected,
                Invariant(id));
        }

        // The counts the fixture README states, so a silently narrowed workbook is not silently
        // fine. The two numbers differ by exactly the override: the workbook names SIXTEEN of
        // §16.2's aliased ids (23–36, 50, 58), and FIFTEEN of them are still approximated, because
        // 58's declared numFmt wins and takes that id's substitution — and its W2103 — away.
        ReferencedIds().Count(FallbackIds.Contains).ShouldBe(16);
        ReferencedIds().Count(id =>
            BuiltInFormatCodes.Resolve(NumFixtures.BuiltinOverrides, id).Origin
                == NumberFormatOrigin.Approximated).ShouldBe(15);
    }

    [Fact]
    public void The_accounting_ids_are_asserted_against_the_measured_codes_and_not_against_General()
    {
        // The inverse of the guard this replaces. Until RE-777 the fixture asserted 41–44 against
        // the General fallback and a test here stopped anyone supplying a code string, because §16
        // pinned none and a written-from-memory row is what OPEN-12 exists to prevent. §16 now
        // pins all four from Excel's own saved file, so what has to be guarded is the opposite
        // slip: a revert to General would put the fixture back to asserting a substitution the
        // engine no longer makes, and it would do so silently — General renders, so only the id's
        // origin gives it away.
        foreach (int id in Enumerable.Range(41, 4))
        {
            BuiltInFormatCodes.Pinned.ContainsKey(id).ShouldBeTrue();
            NumBuiltinCase one = NumFixtures.BuiltinCases.Single(entry => entry.Id == id);

            one.Cell.Code.ShouldBe(BuiltInFormatCodes.Pinned[id], Invariant(id));
            one.Cell.Code.ShouldNotBe(BuiltInFormatCodes.General, Invariant(id));
            BuiltInFormatCodes.Resolve(NumFixtures.BuiltinOverrides, id).Origin.ShouldBe(
                NumberFormatOrigin.BuiltIn,
                Invariant(id));
        }

        // All four are §16's only four-section codes, which is what makes them reachable by a text
        // value as well as a number — and is the structural difference from every other pinned row.
        foreach (int id in Enumerable.Range(41, 4))
        {
            BuiltInFormatCodes.Pinned[id].Count(static character => character == ';').ShouldBe(
                3,
                Invariant(id));
        }
    }

    [Fact]
    public void Each_two_section_id_is_probed_from_both_sides_and_only_the_red_negatives_colour()
    {
        // §16's eight two-section ids are the reason this fixture depends on §6 and §14 at all, and
        // a fixture that probed them only from the positive side would exercise neither: section 2
        // is reached only by a negative value, and the [Red] four carry their modifier there. So
        // both probes per id, the colour asserted where §16 puts it, and — the half that catches a
        // colour leaking forward — `null` asserted explicitly everywhere else.
        ExpectedStringsCase[] cases = [.. ExpectedStrings.Load(NumFixtures.Builtins).Cases];
        cases.Length.ShouldBe(NumFixtures.BuiltinCases.Count);

        foreach (int id in TwoSectionIds)
        {
            List<int> rows = [.. Indices(id)];
            rows.Count.ShouldBe(2, Invariant(id));

            ExpectedStringsCase positive = cases[rows[0]];
            ExpectedStringsCase negative = cases[rows[1]];
            double probe = positive.Value.Number.ShouldNotBeNull(Invariant(id));
            probe.ShouldBeGreaterThan(0, Invariant(id));
            negative.Value.Number.ShouldBe(-probe, Invariant(id));

            positive.Expect.ColorOverrideStated.ShouldBeTrue(Invariant(id));
            positive.Expect.ColorOverride.ShouldBeNull(
                customMessage: $"id {Invariant(id)}: §16 puts the modifier in section 2, so the "
                    + "positive probe must state that there is no colour rather than leave it open");

            negative.Expect.ColorOverrideStated.ShouldBeTrue(Invariant(id));
            negative.Expect.ColorOverride.ShouldBe(
                RedSecondSectionIds.Contains(id) ? "#FF0000FF" : null,
                Invariant(id));
        }

        // No other case may state a colour: §16 prints `[Red]` in four rows and nowhere else.
        foreach (int index in Enumerable.Range(0, cases.Length))
        {
            if (RedSecondSectionIds.Contains(NumFixtures.BuiltinCases[index].Id)
                && cases[index].Value.Number < 0)
            {
                continue;
            }

            cases[index].Expect.ColorOverride.ShouldBeNull(cases[index].Cell);
        }
    }

    [Fact]
    public void The_fixture_reaches_every_value_class_section_16_can_produce()
    {
        // §16's codes are not all numbers: 14–22, 27–36, 45–47 and 50–58 are Date sections and 49
        // is the Text one, and the class is what FS-02 §17 aligns and hashes by. A probe list that
        // rendered a date code against a number — or never reached `@` — would assert §16's code
        // strings while saying nothing about what those codes are.
        ExpectedStringsCase[] cases = [.. ExpectedStrings.Load(NumFixtures.Builtins).Cases];

        cases.Select(static item => item.Expect.Class).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["Date", "Number", "Text"]);

        // Bound to the ids, so the classes cannot be reached by the wrong cells: the one text code
        // §16 prints is id 49's, and the reserved date block renders as a date where the reserved
        // number block renders as a number.
        Class(cases, 49).ShouldBe("Text");
        Class(cases, 23).ShouldBe("Number");
        Class(cases, 27).ShouldBe("Date");
        Class(cases, 47).ShouldBe("Date");
        Class(cases, 41).ShouldBe("Number");
    }

    [Fact]
    public void Every_case_is_silent_at_this_tier()
    {
        // The claim that keeps the fixture honest about where its W2103 comes from. Every code in
        // it is one §16 publishes, so nothing here may raise a compile-time or per-occurrence
        // diagnostic — and in particular a fallback id must NOT raise W2103 through Compile, which
        // is §5's carrier row ("it fires at id → code resolution, which is upstream of Compile") and
        // is why §1's DiagnosticKind has no member for it.
        foreach (ExpectedStringsCase item in ExpectedStrings.Load(NumFixtures.Builtins).Cases)
        {
            item.Expect.Warnings.ShouldBeEmpty(item.Cell);
            item.Expect.Features.ShouldBeNull(item.Cell);
        }

        NumberFormatWarnings.Rows
            .Select(static row => row.Code)
            .ShouldContain(NumberFormatWarnings.BuiltInApproximated);
        Enum.GetValues<DiagnosticKind>()
            .Select(static kind => kind.ToString())
            .ShouldNotContain("BuiltInApproximated");
    }

    [Theory]
    [InlineData(59)]
    [InlineData(60)]
    [InlineData(100)]
    [InlineData(163)]
    public void No_id_above_section_16s_index_resolves(int id)
    {
        // §16 "is the complete index for the id space 0–58", and 163 is the last id before the
        // range a workbook may define for itself. The whole span is swept below; these four are
        // the boundaries worth naming in a failure message.
        BuiltInFormatCodes.Resolve(null, id).Origin.ShouldBe(NumberFormatOrigin.Unknown);
        BuiltInFormatCodes.Pinned.ContainsKey(id).ShouldBeFalse();
    }

    [Fact]
    public void Nothing_from_59_to_163_is_in_the_table_and_everything_below_59_is()
    {
        // The boundary as one sweep rather than four samples: 58 is the last id §16 accounts for
        // and 164 is the first a custom numFmt conventionally takes, so the whole gap between them
        // must answer "not a built-in" — the arm FS-01 §6.3 step 3 turns into W2001 + General.
        foreach (int id in Enumerable.Range(59, 105))
        {
            BuiltInFormatCodes.Resolve(null, id).ShouldBe(
                new EffectiveNumberFormat(id, BuiltInFormatCodes.General, NumberFormatOrigin.Unknown),
                Invariant(id));
        }

        foreach (int id in Enumerable.Range(0, 59))
        {
            BuiltInFormatCodes.Resolve(null, id).Origin.ShouldNotBe(
                NumberFormatOrigin.Unknown,
                Invariant(id));
        }
    }

    /// <summary>The distinct <c>numFmtId</c>s the fixture's <c>cellXfs</c> entries name, ascending.</summary>
    private static IEnumerable<int> ReferencedIds() =>
        NumFixtures.BuiltinCases.Select(static one => one.Id).Distinct().Order();

    /// <summary>The rows carrying an id, in workbook order.</summary>
    private static IEnumerable<int> Indices(int id) =>
        Enumerable.Range(0, NumFixtures.BuiltinCases.Count)
            .Where(index => NumFixtures.BuiltinCases[index].Id == id);

    /// <summary>The class the fixture states for an id's first cell.</summary>
    private static string? Class(ExpectedStringsCase[] cases, int id) =>
        cases[Indices(id).First()].Expect.Class;

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
