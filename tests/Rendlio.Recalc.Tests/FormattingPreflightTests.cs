using System.Text.RegularExpressions;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// FS-11 §2.7 (c)'s per-rule preflight and (g)'s two engine-failure cases — every cause, who
/// decides it, and the words FS-04's W2502 <c>{reason}</c> hole expects for it.
/// </summary>
/// <remarks>
/// FS-04 §5.11 is the oracle for the three causes it spells out, and it is read out of the document
/// rather than transcribed: the reason text is a published report string shared by two modules, and
/// a hand copy of it is exactly as trustworthy as the last time somebody re-read both.
/// </remarks>
public sealed partial class FormattingPreflightTests
{
    private const string Origin = "=SUM(A1:A5)>0";

    /// <summary>
    /// FS-04 §5.11 spells five of the causes verbatim, and this reproduces them from the
    /// document. The <c>{detail}</c> hole is filled with itself, so the assertion is against the
    /// template rather than against one run's message.
    /// </summary>
    [Fact]
    public void The_reasons_FS_04_spells_out_are_reproduced_exactly()
    {
        string[] published = PublishedReasons();

        published.ShouldContain(
            new ExpressionRefusal(ExpressionRefusalKind.EngineUnavailable, string.Empty, "{detail}").Reason);
        published.ShouldContain(
            new ExpressionRefusal(ExpressionRefusalKind.OutsideProfile, "BAHTTEXT", string.Empty).Reason);
        published.ShouldContain(new ExpressionRefusal(
            ExpressionRefusalKind.UncertifiedForm,
            "function VLOOKUP with several cells as argument 1",
            string.Empty).Reason);
        published.ShouldContain(
            "operand 1: "
            + new ExpressionRefusal(ExpressionRefusalKind.ExcludedByDesign, "INDIRECT", string.Empty).Reason);
        published.ShouldContain(
            new ExpressionRefusal(ExpressionRefusalKind.UnresolvableName, "today", string.Empty).Reason);
    }

    /// <summary>
    /// Every cause names itself. FS-04 §5.11: "<c>{reason}</c> names the one that fired" — so a
    /// kind with no reason, or two kinds with one reason, would leave a consumer unable to tell
    /// which of them happened.
    /// </summary>
    [Fact]
    public void Every_cause_produces_its_own_reason()
    {
        string[] reasons =
        [
            .. Enum.GetValues<ExpressionRefusalKind>()
                .Select(kind => new ExpressionRefusal(kind, "SUBJECT", "DETAIL").Reason),
        ];

        reasons.Length.ShouldBe(
            12,
            "FS-11 §2.7 states nine preflight rows, the first of them with a kind for the function "
            + "and one for the form of its call, and two engine-failure cases.");
        reasons.ShouldAllBe(static reason => reason.Length > 0);
        reasons.Distinct(StringComparer.Ordinal).Count().ShouldBe(reasons.Length);
    }

    /// <summary>
    /// The causes are an enum and <see cref="ExpressionRefusal"/> does not range-check it, so the
    /// adapter decoding FS-11 §5.2's refusal byte can build another one under an ABI version
    /// skew — the same decode fault <see cref="EngineValue"/>'s kind tag has, and the same answer.
    /// <see cref="ExpressionRefusal.Reason"/> refuses it by name rather than defaulting to a
    /// sentence, because that string is what FS-04's W2502 publishes as <c>{reason}</c>: a cause
    /// the engine cannot name, published as though it could, is a compat report that misreports a
    /// rule's fate — which FS-09 §1's whole contract is written against.
    /// </summary>
    [Fact]
    public void A_cause_outside_the_list_has_no_reason_to_state()
    {
        var beyond = new ExpressionRefusal((ExpressionRefusalKind)99, "SUBJECT", "DETAIL");

        Should.Throw<ArgumentOutOfRangeException>(() => beyond.Reason)
            .ParamName.ShouldBe(nameof(ExpressionRefusal.Kind));
    }

    /// <summary>
    /// FS-04 §5.11's split for composing the hole: a cause that belongs to the rule as a whole is
    /// stated alone, "because naming a construct would suggest the others were fine". That is
    /// (g)'s two cases and nothing else — the others are decided from one formula's own text.
    /// </summary>
    [Theory]
    [InlineData(ExpressionRefusalKind.EngineUnavailable, true)]
    [InlineData(ExpressionRefusalKind.EngineFault, true)]
    [InlineData(ExpressionRefusalKind.OutsideProfile, false)]
    [InlineData(ExpressionRefusalKind.UncertifiedForm, false)]
    [InlineData(ExpressionRefusalKind.ExcludedByDesign, false)]
    [InlineData(ExpressionRefusalKind.UnresolvableName, false)]
    [InlineData(ExpressionRefusalKind.ParserRejected, false)]
    [InlineData(ExpressionRefusalKind.StructuralLimit, false)]
    [InlineData(ExpressionRefusalKind.OutOfSheetReanchor, false)]
    [InlineData(ExpressionRefusalKind.ExternalReference, false)]
    [InlineData(ExpressionRefusalKind.ArrayFormula, false)]
    [InlineData(ExpressionRefusalKind.StructuredReference, false)]
    public void Only_the_two_engine_cases_belong_to_the_whole_rule(ExpressionRefusalKind kind, bool whole) =>
        new ExpressionRefusal(kind, "SUBJECT", "DETAIL").BelongsToTheWholeRule.ShouldBe(whole);

    /// <summary>
    /// The theory above answers for one kind per row, which leaves it able to go stale by omission
    /// rather than by contradiction: another kind would simply not be asked. This pins the row
    /// set against the enum, so a kind added without a row reddens here and the answer is decided
    /// rather than defaulted.
    /// </summary>
    [Fact]
    public void Every_cause_is_asked_which_side_of_that_split_it_falls_on()
    {
        ExpressionRefusalKind[] asked =
        [
            .. typeof(FormattingPreflightTests)
                .GetMethod(nameof(Only_the_two_engine_cases_belong_to_the_whole_rule))!
                .GetCustomAttributes(typeof(InlineDataAttribute), inherit: false)
                .Cast<InlineDataAttribute>()
                .Select(row => (ExpressionRefusalKind)row.GetData(null!).Single()[0]!),
        ];

        asked.ShouldBe(Enum.GetValues<ExpressionRefusalKind>(), ignoreOrder: true);
    }

    /// <summary>
    /// Rows 3 to 8 are the engine's (§4 rule 1): it reports them as a populated refusal rather than
    /// as a fault, and the adapter hands them on unchanged — same kind, same subject — so a refused
    /// rule reads the same downstream whichever side decided it.
    /// </summary>
    [Theory]
    [InlineData(ExpressionRefusalKind.ParserRejected)]
    [InlineData(ExpressionRefusalKind.UnresolvableName)]
    [InlineData(ExpressionRefusalKind.ExternalReference)]
    [InlineData(ExpressionRefusalKind.ArrayFormula)]
    [InlineData(ExpressionRefusalKind.StructuredReference)]
    [InlineData(ExpressionRefusalKind.StructuralLimit)]
    public void An_engine_reported_refusal_is_passed_through(ExpressionRefusalKind kind)
    {
        var cause = new ExpressionRefusal(kind, "offender", "as the engine put it");
        using var engine = new FakeRecalcEngine(_ => PreparedExpression.Refused(cause));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal).ShouldBeNull();

        refusal.ShouldBe(cause);
        evaluation.ExpressionEvaluator!.Prepared.ShouldBe(
            1,
            "FS-11 §2.7 (h) rule 3 counts a rule as prepared when PrepareExpression RETURNED, with "
            + "or without a populated Refusal.");
        evaluation.ExpressionEvaluator.Refused.ShouldBe(1);
    }

    /// <summary>A parser quotes the formula it stumbled over, and a report quotes none (FS-09 §5).</summary>
    [Fact]
    public void The_reason_of_a_rejected_formula_leaves_out_what_the_parser_said()
    {
        var refusal = new ExpressionRefusal(
            ExpressionRefusalKind.ParserRejected,
            string.Empty,
            "unexpected token at 12 in =$A1=\"Salary\"((");

        refusal.Reason.ShouldBe("the engine's parser rejected the formula");
    }

    /// <summary>
    /// Row 1, and it is Rendlio's: the profile is Rendlio's published promise and the shim does not
    /// read it. <c>LOOKUP</c> is a function the engine registers and nothing has certified.
    /// </summary>
    [Fact]
    public void A_function_outside_the_formatting_scope_is_refused_by_Rendlio()
    {
        ExpressionRefusal refusal = Refused("LOOKUP", "1", "cells").ShouldNotBeNull();

        refusal.Kind.ShouldBe(ExpressionRefusalKind.OutsideProfile);
        refusal.Subject.ShouldBe("LOOKUP");
        refusal.Reason.ShouldBe("function LOOKUP is outside the formatting profile");
    }

    /// <summary>
    /// Row 1 for the form of a call. A certified function is certified in the forms its rows cover:
    /// over several cells the engine may answer for the first one alone, and a <c>TEXT</c> format it
    /// does not know comes back as the number, so any other form is refused in words.
    /// </summary>
    [Theory]
    [InlineData("VLOOKUP cells cells =2 =FALSE", "VLOOKUP with several cells as argument 1")]
    [InlineData("EDATE cells =1", "EDATE with several cells as argument 1")]
    [InlineData("LEN line", "LEN with a whole row or column, or a range that grows, as argument 1")]
    [InlineData("LEN loose", "LEN with several values as argument 1")]
    [InlineData("COUNTIF values =5", "COUNTIF with several values as argument 1")]
    [InlineData("COUNTIF cells", "COUNTIF with 1 argument")]
    [InlineData("COUNTIFS cells 1 cells", "COUNTIFS with 3 arguments")]
    [InlineData("SUM", "SUM with 0 arguments")]
    [InlineData("TODAY 1", "TODAY with 1 argument")]
    [InlineData("WEEKDAY cell =4", "WEEKDAY with an unlisted number as argument 2")]
    [InlineData("WEEKDAY cell =-1", "WEEKDAY with an unlisted number as argument 2")]
    [InlineData("WEEKDAY cell =TRUE", "WEEKDAY with an unlisted constant as argument 2")]
    [InlineData("WEEKDAY cell cell", "WEEKDAY with a cell as argument 2")]
    [InlineData("TEXT cell =\"0.0%\"", "TEXT with an unlisted text as argument 2")]
    [InlineData("TEXT cell 1", "TEXT with a computed value as argument 2")]
    [InlineData("ROUND - =2", "ROUND with nothing as argument 1")]
    public void A_form_no_certification_covers_is_refused_in_words(string call, string named)
    {
        string[] words = call.Split(' ');

        ExpressionRefusal refusal = Refused(words[0], words[1..]).ShouldNotBeNull();

        refusal.Kind.ShouldBe(ExpressionRefusalKind.UncertifiedForm);
        refusal.Reason.ShouldBe("function " + named + " is outside the formatting profile");
    }

    /// <summary>The certified forms, one for every word of the notation.</summary>
    [Theory]
    [InlineData("LEN cells")]
    [InlineData("LEN values")]
    [InlineData("SUM cells values line loose 1 =5")]
    [InlineData("AND 1 1 1 1 1 1 cell")]
    [InlineData("COUNTIF line cell")]
    [InlineData("COUNTIFS cells 1 cells =\">0\"")]
    [InlineData("SUMIFS line line 1 line 1")]
    [InlineData("WEEKDAY cell =2")]
    [InlineData("WEEKDAY cell")]
    [InlineData("TEXT cells =\"DDD\"")]
    [InlineData("IF 1 =1")]
    [InlineData("IF 1 - =1")]
    [InlineData("INDEX cells - =1")]
    [InlineData("ROW")]
    [InlineData("TODAY")]
    public void A_certified_form_passes(string call)
    {
        string[] words = call.Split(' ');

        Refused(words[0], words[1..]).ShouldBeNull();
    }

    /// <summary>
    /// A question the engine refuses while it evaluates — a criterion Excel reads in another way,
    /// say — is a refusal in words too, and not a fault of the engine.
    /// </summary>
    [Fact]
    public void A_question_refused_while_evaluating_is_no_engine_fault()
    {
        using var engine = new FakeRecalcEngine(
            evaluate: static _ => throw new RecalcEngineException(4, "a criterion with <> (S!R1C1)"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);
        PreparedRuleExpression prepared =
            evaluation.Prepare(0, new CellRef(1, 1), Origin, out _).ShouldNotBeNull();

        ExpressionRefusal refusal = evaluation
            .Evaluate(prepared, [new CellRef(1, 1)], CancellationToken.None)
            .Refusal
            .ShouldNotBeNull();

        refusal.Kind.ShouldBe(ExpressionRefusalKind.UncertifiedForm);
        refusal.Reason.ShouldBe("a criterion with <> (S!R1C1) is outside the formatting profile");
    }

    /// <summary>What the published profile says to one call, null when it lets it pass.</summary>
    private static ExpressionRefusal? Refused(string function, params string[] arguments)
    {
        PreparedExpression said = FakeRecalcEngine.Accepted(function) with
        {
            Calls = [new FunctionCall(function, arguments)],
        };
        using var engine = new FakeRecalcEngine(_ => said);
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal);
        return refusal;
    }

    /// <summary>
    /// Row 2, checked before row 1: a §3.4 function is outside every profile <em>by definition</em>
    /// and can never be added to v1.x, so reporting it as merely outside the scope would publish a
    /// cause implying a certification could fix it. FS-11 §5.2 is the sentence followed — the
    /// adapter "reads that name against §3.4's table and spec/recalc-profile-v1.yaml before it
    /// chooses the kind".
    /// </summary>
    [Fact]
    public void An_excluded_by_design_function_is_refused_as_excluded_rather_than_as_out_of_scope()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("RAND"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal).ShouldBeNull();

        refusal!.Kind.ShouldBe(ExpressionRefusalKind.ExcludedByDesign);
        refusal.Subject.ShouldBe("RAND");
    }

    /// <summary>
    /// The clock row is not row 2's. FS-11 §2.7 (c) row 2 excepts it — "(d) binds it instead" — so
    /// <c>TODAY</c> reaches row 1 like any other function, and RE-1185 certified it there: the
    /// rule now PREPARES, which is the strongest form this assertion can take. Before the
    /// certification it could only say that the refusal named row 1 rather than row 2; a rule that
    /// survives the whole preflight says the same thing and says it about the shipped state.
    /// </summary>
    /// <param name="function">The clock function under test.</param>
    [Theory]
    [InlineData("NOW")]
    [InlineData("TODAY")]
    public void The_clock_row_is_not_refused_as_excluded_by_design(string function)
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted(function));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal)
            .ShouldNotBeNull(
                "FS-11 §3.4's clock row is bound rather than excluded (§2.7 (d)), and phase 3e "
                + "certified both functions, so neither row 1 nor row 2 of §2.7 (c) refuses it.");

        refusal.ShouldBeNull();
    }

    /// <summary>A rule whose every function the profile publishes passes the preflight.</summary>
    [Fact]
    public void A_profile_listed_function_passes()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("SUM", "WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, CertifyingProfile("SUM", "WEEKDAY"));

        PreparedRuleExpression? prepared = evaluation.Prepare(
            1,
            new CellRef(5, 4),
            Origin,
            out ExpressionRefusal? refusal);

        refusal.ShouldBeNull();
        prepared.ShouldNotBeNull();
        prepared.SheetIndex.ShouldBe(1);
        prepared.Origin.ShouldBe(new CellRef(5, 4));
        prepared.FormulaText.ShouldBe(Origin);
        prepared.Functions.ShouldBe(["SUM", "WEEKDAY"]);
        evaluation.ExpressionEvaluator!.Prepared.ShouldBe(1);
        evaluation.ExpressionEvaluator.Refused.ShouldBe(0);
    }

    /// <summary>
    /// Row 1 reads the profile case-insensitively, and this is the half of that decision with a
    /// consequence: the profile is written in ECMA-376's canonical upper case while the name the
    /// preflight is given is the shim's spelling, so an ordinal comparison here would refuse a rule
    /// "because the formatting scope does not name it" while the scope names it in another case.
    /// That is the false refusal (c)'s "names the function or the cause" exists to avoid, and it is
    /// the one difference between a certified profile and a conforming shim that nothing else in
    /// this suite would show — every other row spells the function exactly as the profile does.
    /// </summary>
    /// <param name="spelling">How the engine reported the function.</param>
    [Theory]
    [InlineData("weekday")]
    [InlineData("Weekday")]
    [InlineData("WEEKDAY")]
    public void A_certified_function_passes_whatever_the_engine_spells_it(string spelling)
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted(spelling));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, CertifyingProfile("WEEKDAY"));

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal)
            .ShouldNotBeNull();

        refusal.ShouldBeNull();
        evaluation.ExpressionEvaluator!.Refused.ShouldBe(0);
    }

    /// <summary>
    /// Row 8's length third, measured here by a linear count and not by a grammar (FS-11 §1
    /// constraint 1). The maximum is FS-11 §3.2's 8,192 characters.
    /// </summary>
    [Fact]
    public void A_formula_longer_than_the_structural_maximum_is_refused()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted());
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, CertifyingProfile());

        string overlong = "=" + new string('1', FormattingEvaluation.MaxFormulaTextLength);
        overlong.Length.ShouldBe(FormattingEvaluation.MaxFormulaTextLength + 1);

        evaluation.Prepare(0, new CellRef(1, 1), overlong, out ExpressionRefusal? refusal).ShouldBeNull();

        refusal!.Kind.ShouldBe(ExpressionRefusalKind.StructuralLimit);
        refusal.Reason.ShouldContain("8192");

        // Exactly at the maximum is inside it: §3.2 states the caps as "<= 8,192".
        evaluation.Prepare(0, new CellRef(1, 1), overlong[..^1], out ExpressionRefusal? allowed)
            .ShouldNotBeNull();
        allowed.ShouldBeNull();
    }

    /// <summary>
    /// An engine that flags a construct §2.7 (c) refuses and reports no refusal has contradicted
    /// itself — §4 rule 1 makes rows 3 to 5 a populated <c>Refusal</c>, and the flags are
    /// "unspecified" wherever one is. Passing it through would evaluate an expression FS-11
    /// refuses, so it is a fault: the rule is refused and the pass goes on.
    /// </summary>
    [Theory]
    [InlineData("external")]
    [InlineData("array")]
    [InlineData("structured")]
    public void An_engine_that_flags_a_refused_construct_without_refusing_is_a_fault(string flag)
    {
        PreparedExpression contradictory = FakeRecalcEngine.Accepted() with
        {
            HasExternalRef = flag == "external",
            IsArrayFormula = flag == "array",
            HasStructuredRef = flag == "structured",
        };

        using var engine = new FakeRecalcEngine(_ => contradictory);
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, CertifyingProfile());

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal).ShouldBeNull();

        refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);
        refusal.Reason.ShouldContain("two different things");
    }

    /// <summary>
    /// FS-11 §2.7 (g) <b>case 1</b>: the library is missing, so no handle is ever produced. Every
    /// rule that needed the engine is refused by the adapter, the identity fields are null — the
    /// one state in which they are — and the run continues. Nine rules report
    /// <c>prepared: 0, evaluated: 0, partial: 0, refused: 9, skipped: 0</c>, which is the
    /// counterexample FS-09 §2 rule 5 quotes to show <c>refused</c> is not <c>prepared −
    /// evaluated</c>.
    /// </summary>
    [Fact]
    public void An_engine_that_never_loaded_refuses_every_rule_and_reports_no_identity()
    {
        using var evaluation = FormattingEvaluation.Unavailable("librendlio_recalc not found");

        for (int rule = 0; rule < 9; rule++)
        {
            evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal).ShouldBeNull();
            refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineUnavailable);
            refusal.Reason.ShouldBe("engine unavailable: librendlio_recalc not found");
        }

        evaluation.EngineIdentity.ShouldBeNull();
        evaluation.ExpressionEvaluator.ShouldBe(
            new Rendlio.Report.ExpressionEvaluatorReport(null, null, 0, 0, 0, 9, 0));
    }

    /// <summary>
    /// The factory throwing is case 1 too, and its message becomes the cause: a build with no
    /// native asset behaves exactly as a build carrying one behaves on a workbook whose rules are
    /// all out of profile — on the page and on the exit-code ladder.
    /// </summary>
    [Fact]
    public void A_factory_that_throws_or_returns_null_is_case_1()
    {
        using ResourceGovernor governor = RecalcFixtures.Governor();

        using var thrown = FormattingEvaluation.Create(
            (out string? _) => throw new DllNotFoundException("librendlio_recalc"),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited());

        thrown.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? fromThrow).ShouldBeNull();
        fromThrow!.Kind.ShouldBe(ExpressionRefusalKind.EngineUnavailable);
        fromThrow.Reason.ShouldContain("librendlio_recalc");

        using var absent = FormattingEvaluation.Create(
            RecalcFixtures.Source(null),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited());

        absent.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? fromNull).ShouldBeNull();
        fromNull!.Kind.ShouldBe(ExpressionRefusalKind.EngineUnavailable);
        absent.EngineIdentity.ShouldBeNull();
    }

    /// <summary>
    /// FS-11 &#167;2.7 (g) case 1's <c>{detail}</c> is the <em>source's</em>, carried through
    /// <see cref="EngineSource"/>'s out parameter rather than recovered from an exception.
    /// </summary>
    /// <remarks>
    /// <para><b>Why the parameter exists.</b> The four causes case 1 covers — a library that is
    /// missing, that will not load, that answers the wrong ABI version, or that reports an empty
    /// registry — are the ordinary state of a checkout carrying no shim, and
    /// <see cref="NativeRecalcEngine.TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/>
    /// documents that it never throws for any of them. With the probe moved inside the source (FS-11
    /// &#167;2.7 (b)), a delegate that could only answer <see langword="null"/> would leave two ways to
    /// get the cause to FS-04 &#167;5.11's <c>{reason}</c>, and both are wrong: an exception raised for
    /// the normal case, or the probe's own text — the locations searched and the build command —
    /// replaced by a sentence this class invented.</para>
    /// <para>The invented sentence still exists, for a source that answers nothing and says nothing
    /// about why; the second half of this test is that it is reached only then.</para>
    /// </remarks>
    [Fact]
    public void A_source_that_answers_no_engine_publishes_the_reason_it_gave()
    {
        const string Probed = "no rendlio_recalc_shim under runtimes/win-x64/native/; build one with "
            + "`pwsh -File tools/recalc-shim/build.ps1`";

        using ResourceGovernor governor = RecalcFixtures.Governor();

        using var probed = FormattingEvaluation.Create(
            static (out string? unavailableDetail) =>
            {
                unavailableDetail = Probed;
                return null;
            },
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited());

        probed.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? withReason).ShouldBeNull();
        withReason!.Kind.ShouldBe(ExpressionRefusalKind.EngineUnavailable);
        withReason.Reason.ShouldBe("engine unavailable: " + Probed);
        probed.EngineIdentity.ShouldBeNull();

        using var silent = FormattingEvaluation.Create(
            RecalcFixtures.Source(null),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited());

        silent.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? withNone).ShouldBeNull();
        withNone!.Reason.ShouldBe(
            "engine unavailable: the engine factory produced no engine",
            "a source that ran no probe has no probe to report, and FS-04 §5.11's {reason} may not "
            + "be left empty.");
    }

    /// <summary>
    /// FS-11 &#167;2.7 (b)'s "decided on that first ask and held for every rule after it", on (g)
    /// <b>case 1</b>'s side: the source is called once, and every later rule is refused with the
    /// first answer's cause — even where calling it again would now produce an engine.
    /// </summary>
    /// <param name="answer">How the source's one call ends: no engine with a reason, or a throw.</param>
    /// <remarks>
    /// <para><b>Why a source whose answer changes.</b> One that failed the same way on every call
    /// would make a retry cost a probe per rule and change nothing else, so the refusals and the
    /// counts could not tell "held" from "retried" — only the call count could. This one fails on its
    /// first call and would hand out a working engine on any later one, which is the shape in which a
    /// retry changes the <em>report</em>: the first rule refused as "engine unavailable", the rest
    /// prepared against an engine the same object then names. That is (h) rule 2's "no handle was
    /// ever produced" and a handle's identity in one run's record — the reason
    /// <see cref="FormattingEvaluation.EngineIdentity"/> is read once, applied one step earlier.</para>
    /// <para><b>The nine-rule case 1 above cannot see this either way.</b>
    /// <see cref="FormattingEvaluation.Unavailable"/> holds its cause from construction and has no
    /// source to call, so it reaches neither the first ask's load nor a second one.</para>
    /// </remarks>
    [Theory]
    [InlineData("null")]
    [InlineData("throw")]
    public void A_case_1_answer_is_held_for_every_rule_after_the_first(string answer)
    {
        const int Rules = 4;
        const string FirstAnswer = "no rendlio_recalc_shim under runtimes/win-x64/native/";

        using var loadable = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("SUM"));
        using ResourceGovernor governor = RecalcFixtures.Governor();

        int asked = 0;

        using var evaluation = FormattingEvaluation.Create(
            (out string? unavailableDetail) =>
            {
                unavailableDetail = null;

                if (++asked > 1)
                {
                    return loadable;
                }

                if (answer == "throw")
                {
                    throw new DllNotFoundException(FirstAnswer);
                }

                unavailableDetail = FirstAnswer;
                return null;
            },
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            CertifyingProfile("SUM"),
            governor,
            RecalcFixtures.Unlimited());

        List<ExpressionRefusal?> refusals = [];
        for (int rule = 0; rule < Rules; rule++)
        {
            evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal);
            refusals.Add(refusal);
        }

        asked.ShouldBe(
            1,
            "FS-11 §2.7 (b): (g) case 1 is decided on the first ask and held for every rule after it, "
            + "so the source is called once however many rules ask.");
        loadable.Loads.ShouldBe(0, "and the engine a second call would have found is never loaded.");

        refusals.ShouldBe(
            Enumerable.Repeat<ExpressionRefusal?>(
                new ExpressionRefusal(ExpressionRefusalKind.EngineUnavailable, string.Empty, FirstAnswer),
                Rules),
            "every rule carries the first answer's cause, which FS-11 §2.7 (b) says the hold leaves "
            + "unchanged.");

        evaluation.EngineIdentity.ShouldBeNull();
        evaluation.ExpressionEvaluator.ShouldBe(
            new Rendlio.Report.ExpressionEvaluatorReport(null, null, 0, 0, 0, Rules, 0));
    }

    /// <summary>
    /// FS-11 §2.7 (g) <b>case 2</b>, the <c>load_workbook</c> half. Routing it here rather than to
    /// case 1 is the deliberate part: the engine handle exists, so the identity is readable and is
    /// reported, and what records the failure is <c>prepared: 0</c> rather than a withheld name.
    /// Emitting nulls would tell every consumer the library never loaded — about a run whose engine
    /// is sitting right there.
    /// </summary>
    /// <remarks>
    /// <b>Several rules, and the load counted, because "every rule" is two claims.</b> One rule
    /// shows that the fault refuses; only a second shows the fault is <em>held</em> — FS-11 &#167;2.7
    /// (b) decides it on the first ask, so the workbook is loaded once however many rules it refuses.
    /// A load retried per rule refuses each of them with this same cause and reports these same
    /// counts, so <see cref="FakeRecalcEngine.Loads"/> is the one thing here that tells the two
    /// apart. On the shipped source the retry would create a fresh native engine per rule, marshal the
    /// whole model across the ABI again each time, and leave the engine before it undisposed.
    /// </remarks>
    [Fact]
    public void A_load_workbook_fault_refuses_every_rule_and_still_names_the_engine()
    {
        const int Rules = 3;

        using var engine = new FakeRecalcEngine
        {
            LoadFailure = static () => new InvalidOperationException("values plane truncated"),
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        for (int rule = 0; rule < Rules; rule++)
        {
            evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? refusal).ShouldBeNull();

            refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);
            refusal.Reason.ShouldBe("engine fault: values plane truncated");
        }

        engine.Loads.ShouldBe(
            1,
            "FS-11 §2.7 (b): the load_workbook fault is decided on the first ask and held, so the "
            + "workbook is loaded once however many rules the fault refuses.");
        engine.Prepares.ShouldBeEmpty("There is no workbook handle to prepare against.");

        evaluation.EngineIdentity.ShouldBe(engine.Info);
        evaluation.ExpressionEvaluator.ShouldBe(
            new Rendlio.Report.ExpressionEvaluatorReport("fakecalc", "1.2.3", 0, 0, 0, Rules, 0));
    }

    /// <summary>
    /// Case 2's per-call half: a fault from the analysis belongs to one call and refuses that rule
    /// only, "after which the adapter goes on to the next". The faulted rule is not counted as
    /// prepared — (h) rule 3 names it as one of the three shapes where that count falls short.
    /// </summary>
    [Fact]
    public void A_prepare_fault_refuses_that_rule_only()
    {
        int call = 0;
        using var engine = new FakeRecalcEngine(_ => ++call == 1
            ? throw new InvalidOperationException("wire decode failed")
            : FakeRecalcEngine.Accepted("SUM"));

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, CertifyingProfile("SUM"));

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? faulted).ShouldBeNull();
        faulted!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out ExpressionRefusal? next).ShouldNotBeNull();
        next.ShouldBeNull();

        evaluation.ExpressionEvaluator!.Prepared.ShouldBe(1);
        evaluation.ExpressionEvaluator.Refused.ShouldBe(1);
    }

    /// <summary>
    /// FS-11 §2.7 (h) rule 1: the object is absent only when no rule needed the engine, "so a
    /// workbook with no expression formatting produces the report it produces today, byte for
    /// byte". Absence never means "no engine" — case 1 above is present-with-nulls.
    /// </summary>
    [Fact]
    public void The_report_object_is_absent_when_no_rule_needed_the_engine()
    {
        using var engine = new FakeRecalcEngine();
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        evaluation.ExpressionEvaluator.ShouldBeNull();
    }

    /// <summary>
    /// The date system is the model's, checked rather than trusted: FS-01 §4.4's two epochs are
    /// 1,462 days apart, so a serial computed under the wrong one compares against a date just over
    /// four years away.
    /// </summary>
    [Fact]
    public void A_date_system_that_is_not_the_models_is_refused()
    {
        using ResourceGovernor governor = RecalcFixtures.Governor();

        Should.Throw<ArgumentException>(() => FormattingEvaluation.Create(
            RecalcFixtures.Source(null),
            RecalcFixtures.Workbook(DateSystem.Date1900),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1904,
            RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited()));
    }

    /// <summary>A sheet index naming no sheet is a caller defect, not a refusal.</summary>
    [Fact]
    public void A_sheet_index_naming_no_sheet_is_refused()
    {
        using var engine = new FakeRecalcEngine();
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        Should.Throw<ArgumentOutOfRangeException>(
            () => evaluation.Prepare(2, new CellRef(1, 1), Origin, out _));
    }

    /// <summary>The handle and the engine are both released, and the handle first.</summary>
    [Fact]
    public void Disposal_releases_the_workbook_handle_and_the_engine()
    {
        using var engine = new FakeRecalcEngine();
        using ResourceGovernor governor = RecalcFixtures.Governor();

        FormattingEvaluation evaluation = Create(governor, engine);
        engine.Handle.ShouldBeNull("FS-11 §2.7 (b) loads on the first rule that asks, not here.");

        evaluation.Prepare(0, new CellRef(1, 1), Origin, out _);
        engine.Handle.ShouldNotBeNull();

        evaluation.Dispose();
        evaluation.Dispose();

        engine.Handle.Disposed.ShouldBeTrue();
        engine.Disposed.ShouldBeTrue();
    }

    /// <summary>
    /// A profile whose formatting scope certifies <paramref name="functions"/> — what RE-1185
    /// produces one function family at a time.
    /// </summary>
    internal static RecalcProfile CertifyingProfile(params string[] functions) => new(
        RecalcProfile.SchemaId,
        "1.0",
        "fakecalc",
        "1.2.3",
        RecalcProfile.ReferenceDateClockBinding,
        new Dictionary<string, IReadOnlyList<ProfileFunction>>(StringComparer.Ordinal)
        {
            [RecalcProfile.FormattingScope] =
                [.. functions.Select(name => new ProfileFunction(name, [], "REC/format-eval-certify", string.Empty))],
        },
        RecalcProfile.Published.ExcludedByDesign,
        RecalcProfile.Published.StructuralExclusions);

    private static FormattingEvaluation Create(
        ResourceGovernor governor,
        FakeRecalcEngine engine,
        RecalcProfile? profile = null) =>
        FormattingEvaluation.Create(
            RecalcFixtures.Source(engine),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            profile ?? RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited());

    /// <summary>
    /// The reason spellings FS-04 §5.11 publishes, read out of the document — every backticked run
    /// in the paragraph that states W2502's causes.
    /// </summary>
    private static string[] PublishedReasons()
    {
        string fs04 = File.ReadAllText(
            Path.Combine(RepoPaths.Root, "docs", "FS", "FS-04-conditional-formatting.md"));

        Match paragraph = RefusalParagraph().Match(fs04);
        paragraph.Success.ShouldBeTrue(
            "FS-04 §5.11's refusal paragraph no longer opens with \"**Refusal.**\" followed by the "
            + "W2502 cause list this test reads. A reworded paragraph is a deliberate edit — move "
            + "this pattern with it rather than leaving the shared report strings unread.");

        string[] quoted = [.. Backticked().Matches(paragraph.Value).Select(match => match.Groups["text"].Value)];
        quoted.ShouldNotBeEmpty("FS-04 §5.11's refusal paragraph quotes no reason at all.");
        return quoted;
    }

    [GeneratedRegex(@"\*\*Refusal\.\*\*.+?\n", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex RefusalParagraph();

    [GeneratedRegex(@"`(?<text>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex Backticked();
}
