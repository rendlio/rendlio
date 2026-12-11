using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// The contracts <see cref="FormattingEvaluation"/> states rather than computes — argument
/// validation, disposal, and the one exception the class deliberately does <b>not</b> convert into
/// a refusal.
/// </summary>
/// <remarks>
/// <para>Every assertion here is a documented promise with no other test behind it. The
/// cancellation rows matter most: FS-12 §9's cancellation ends the run, so an
/// <see cref="OperationCanceledException"/> laundered into an
/// <see cref="ExpressionRefusalKind.EngineFault"/> would turn "the operator stopped this" into "the
/// engine could not do this" — the run would carry on, paint the page with the rule's formatting
/// missing, and report it under FS-04's W2502 as a faithful refusal. Five sites prevent it —
/// <b>three</b> <c>when (failure is not OperationCanceledException)</c> filters and <b>two</b>
/// <c>catch (OperationCanceledException) { throw; }</c> arms — and every one of them is invisible
/// to the rest of this assembly, which reaches them only with faults that are not
/// cancellations.</para>
/// <para><b>No culture theory sits here, and that is a measurement rather than an omission.</b>
/// Every comparison this module makes is <see cref="StringComparer.Ordinal"/> or
/// <see cref="StringComparer.OrdinalIgnoreCase"/>, every message is composed through
/// <see cref="System.Globalization.CultureInfo.InvariantCulture"/>, and the only numbers any of
/// them carries are non-negative integers, which format identically under every culture. The
/// repo-wide <c>InvariantGlobalization</c> (<c>Directory.Build.props</c>) means the hostile culture
/// available without a csproj opt-out is a clone of the invariant one carrying foreign number
/// symbols, and there is nothing in this module for it to move — the shape
/// <c>docs/DEVELOPMENT.md</c> §6 row 3 is about is not reached.</para>
/// </remarks>
public sealed class FormattingEvaluationLifetimeTests
{
    private const string Expression = "=WEEKDAY(D$1,2)>5";

    /// <summary>
    /// Every reference argument <see cref="FormattingEvaluation.Create"/> documents as checked is
    /// checked, and before the date-system comparison that would otherwise dereference the model.
    /// </summary>
    /// <param name="missing">Which argument is passed null.</param>
    [Theory]
    [InlineData("engineSource")]
    [InlineData("workbook")]
    [InlineData("profile")]
    [InlineData("governor")]
    [InlineData("spend")]
    public void Every_reference_argument_of_Create_is_checked(string missing)
    {
        using var engine = new FakeRecalcEngine();
        using ResourceGovernor governor = RecalcFixtures.Governor();

        ArgumentNullException thrown = Should.Throw<ArgumentNullException>(() => FormattingEvaluation.Create(
            missing == "engineSource" ? null! : RecalcFixtures.Source(engine),
            missing == "workbook" ? null! : RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            missing == "profile" ? null! : RecalcProfile.Published,
            missing == "governor" ? null! : governor,
            missing == "spend" ? null! : RecalcFixtures.Unlimited()));

        thrown.ParamName.ShouldBe(missing);
    }

    /// <summary>
    /// <see cref="FormattingEvaluation.Prepare"/> and <see cref="FormattingEvaluation.Evaluate"/>
    /// check the arguments their documentation says they check. <c>formulaText</c> is the one that
    /// matters in practice: a rule whose <c>formula</c> element is absent is a shape FS-04 has to
    /// decide about, and a null reaching the length check would fail as a
    /// <see cref="NullReferenceException"/> from inside the preflight instead.
    /// </summary>
    [Fact]
    public void Both_entry_points_check_their_reference_arguments()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        Should.Throw<ArgumentNullException>(() => evaluation.Prepare(0, new CellRef(1, 4), null!, out _))
            .ParamName.ShouldBe("formulaText");

        Should.Throw<ArgumentNullException>(
            () => evaluation.Evaluate(null!, RecalcFixtures.Column(1), CancellationToken.None))
            .ParamName.ShouldBe("expression");

        Should.Throw<ArgumentNullException>(
            () => evaluation.Evaluate(Prepare(evaluation), null!, CancellationToken.None))
            .ParamName.ShouldBe("cells");

        Should.Throw<ArgumentNullException>(() => FormattingEvaluation.Unavailable(null!))
            .ParamName.ShouldBe("detail");
    }

    /// <summary>
    /// Both entry points refuse a disposed evaluation. The engine and its handle are released by
    /// <see cref="FormattingEvaluation.Dispose"/>, so a call afterwards would hand a freed native
    /// handle to the shim — which is why the class states
    /// <see cref="ObjectDisposedException"/> on both members rather than leaving the second call
    /// to fail wherever the handle happens to be read.
    /// </summary>
    [Fact]
    public void Neither_entry_point_runs_after_disposal()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();

        FormattingEvaluation evaluation = Create(governor, engine);
        PreparedRuleExpression prepared = Prepare(evaluation);
        evaluation.Dispose();

        Should.Throw<ObjectDisposedException>(
            () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _));
        Should.Throw<ObjectDisposedException>(
            () => evaluation.Evaluate(prepared, RecalcFixtures.Column(1), CancellationToken.None));

        // And the second Dispose is a no-op rather than a second release of the same handle: the
        // (g) case 1 instance holds neither, which is the other half of the same guard.
        evaluation.Dispose();
        engine.Handle!.Disposed.ShouldBeTrue();

        using var unavailable = FormattingEvaluation.Unavailable("librendlio_recalc not found");
        unavailable.Dispose();
        unavailable.Dispose();
        Should.Throw<ObjectDisposedException>(
            () => unavailable.Prepare(0, new CellRef(1, 4), Expression, out _));
    }

    /// <summary>
    /// The two members the rule handle put between this suite and the guard it was asserting.
    /// </summary>
    /// <remarks>
    /// <para><b>Why a second test and not a row in the one above.</b> Once
    /// <see cref="FormattingEvaluation.Prepare"/> took a <see cref="PreparedRule"/>, every call in
    /// this assembly spelled <c>Prepare(sheetIndex, origin, …)</c> reaches it through
    /// <see cref="OneFormulaRule"/>, which opens the handle first — so the
    /// <see cref="ObjectDisposedException"/> the test above observes on that line is
    /// <see cref="FormattingEvaluation.Rule"/>'s, and <c>Prepare</c>'s own guard went unexecuted
    /// without a single assertion changing. <see cref="FormattingEvaluation.EvaluateAt"/> arrived
    /// with a guard and no coverage at all.</para>
    /// <para>All four members state the exception because all four read a handle the engine has
    /// released. Three of four is a hole, not a pattern, and this is the half a helper hid.</para>
    /// </remarks>
    [Fact]
    public void The_handle_and_the_single_cell_ask_refuse_a_disposed_evaluation_too()
    {
        using var alive = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using var released = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();

        // The handle and the expression come from an evaluation that is still open, because the
        // disposal guard runs BEFORE the owner check — so a token from elsewhere is exactly what
        // proves the guard is the thing answering, rather than the "came from another evaluation"
        // arm underneath it.
        using FormattingEvaluation other = Create(governor, alive);
        PreparedRuleExpression prepared = Prepare(other);

        using FormattingEvaluation evaluation = Create(governor, released);
        evaluation.Dispose();

        Should.Throw<ObjectDisposedException>(() => evaluation.Rule(0, new CellRef(1, 4)));
        Should.Throw<ObjectDisposedException>(() => evaluation.Prepare(prepared.Rule, Expression, out _));
        Should.Throw<ObjectDisposedException>(
            () => evaluation.EvaluateAt(prepared, new CellRef(1, 4), CancellationToken.None));
    }

    /// <summary>
    /// An evaluation disposed before any rule asked never creates its engine — the one ordering FS-11
    /// &#167;2.7 (b)'s deferred load adds to the disposal guard.
    /// </summary>
    /// <remarks>
    /// <para><b>Why the exception alone proves nothing here.</b> While the engine was created at
    /// composition, <see cref="FormattingEvaluation.Dispose"/> always had it to release. Since the
    /// load moved to the first ask, an evaluation can be disposed with no engine yet, and
    /// <see cref="FormattingEvaluation.Prepare"/>'s guard is all that stands between a late call and
    /// that load. A load taken ahead of the guard would still end in the
    /// <see cref="ObjectDisposedException"/> the two tests above observe — after creating the engine
    /// and loading the workbook once the only <c>Dispose</c> that releases them has already run. In
    /// a build carrying the phase 2a adapter that is a native handle nothing in the process can
    /// reach. The source's call count is what tells the two orders apart.</para>
    /// <para>The rule handle is this evaluation's own and was opened before the disposal — opening
    /// one asks nothing — so the owner check passes and the disposal guard is the only check left in
    /// front of the load.</para>
    /// </remarks>
    [Fact]
    public void An_evaluation_disposed_before_any_rule_asked_never_creates_its_engine()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();

        int asked = 0;

        using var evaluation = FormattingEvaluation.Create(
            (out string? unavailableDetail) =>
            {
                unavailableDetail = null;
                asked++;
                return engine;
            },
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            FormattingPreflightTests.CertifyingProfile("WEEKDAY"),
            governor,
            RecalcFixtures.Unlimited());

        PreparedRule opened = evaluation.Rule(0, new CellRef(1, 4));

        evaluation.Dispose();

        Should.Throw<ObjectDisposedException>(() => evaluation.Prepare(opened, Expression, out _));

        asked.ShouldBe(
            0,
            "a disposed evaluation asks its source for nothing — an engine created now would outlive "
            + "the only Dispose that could release it.");
        engine.Loads.ShouldBe(0, "and no model was marshalled for a rule that was turned away.");
    }

    /// <summary>
    /// FS-11 §2.7 (f) puts a cancellation checkpoint between batches, and a token already cancelled
    /// when the rule starts is the boundary before the first one: nothing crosses the ABI and no
    /// budget unit is spent. Charging FS-04 §8's meter for a batch that was never issued would
    /// leave the sheet's cap short by a rule's worth of cells on a run that produced no page.
    /// </summary>
    [Fact]
    public void A_run_cancelled_before_the_first_batch_asks_the_engine_for_nothing()
    {
        List<int> asks = [];
        using var cancellation = new CancellationTokenSource();
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(10_000, asks));

        PreparedRuleExpression prepared = Prepare(evaluation);
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(
            () => evaluation.Evaluate(prepared, RecalcFixtures.Column(40), cancellation.Token));

        engine.BatchSizes.ShouldBeEmpty("The checkpoint is taken before the batch, not after it.");
        asks.ShouldBeEmpty("A batch that is never issued spends none of FS-04 §8's budget.");
        evaluation.ExpressionEvaluator!.Evaluated.ShouldBe(0);
        evaluation.ExpressionEvaluator.Partial.ShouldBe(0);
        evaluation.ExpressionEvaluator.Skipped.ShouldBe(0);
        evaluation.ExpressionEvaluator.Refused.ShouldBe(0);
    }

    /// <summary>
    /// The second checkpoint between batches is the run's FS-12 §6 governor, which enforces host
    /// cancellation, the wall-clock deadline and the memory cap — a set the caller's own token
    /// says nothing about. Here the token handed to <see cref="FormattingEvaluation.Evaluate"/> is
    /// never cancelled, so only the governor can stop the rule, and it does.
    /// </summary>
    [Fact]
    public void The_runs_governor_stops_a_rule_between_batches_on_its_own()
    {
        using var host = new CancellationTokenSource();
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"))
        {
            AfterBatch = batch =>
            {
                if (batch == 1)
                {
                    host.Cancel();
                }
            },
        };

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, host.Token);
        using FormattingEvaluation evaluation = Create(governor, engine);

        PreparedRuleExpression prepared = Prepare(evaluation);

        Should.Throw<OperationCanceledException>(() => evaluation.Evaluate(
            prepared,
            RecalcFixtures.Column(FormattingEvaluation.BatchSize * 4),
            CancellationToken.None));

        engine.BatchSizes.Count.ShouldBe(
            1,
            "FS-12 §6's governor is checkpointed between batches in its own right — a run whose "
            + "deadline or memory cap has been passed must stop even where the caller's token has "
            + "not been signalled.");
    }

    /// <summary>
    /// A cancellation raised by the engine is not one of FS-11 §2.7 (g)'s two cases. (g) is about
    /// an engine that <em>could not</em> answer, and the run continues past it with the rule
    /// refused; a cancelled run is not continuing at all. Converting one into the other would
    /// publish a W2502 refusal for a rule nobody declined to evaluate, on a page the operator asked
    /// not to have.
    /// </summary>
    /// <param name="where">Which adapter call raises it.</param>
    [Theory]
    [InlineData("prepare")]
    [InlineData("evaluate")]
    public void A_cancellation_from_the_engine_is_never_laundered_into_a_refusal(string where)
    {
        using var engine = new FakeRecalcEngine(
            _ => where == "prepare"
                ? throw new OperationCanceledException()
                : FakeRecalcEngine.Accepted("WEEKDAY"),
            _ => throw new OperationCanceledException());

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        if (where == "prepare")
        {
            Should.Throw<OperationCanceledException>(
                () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _));
            evaluation.ExpressionEvaluator!.Refused.ShouldBe(0);
            return;
        }

        PreparedRuleExpression prepared = Prepare(evaluation);

        Should.Throw<OperationCanceledException>(
            () => evaluation.Evaluate(prepared, RecalcFixtures.Column(4), CancellationToken.None));

        evaluation.ExpressionEvaluator!.Refused.ShouldBe(
            0,
            "(h) rule 3's buckets describe the rules of a run that finished. A cancelled run has "
            + "no report to put this rule in.");
    }

    /// <summary>
    /// The same rule at the two points FS-11 §2.7 (b)'s deferred load can meet a cancellation.
    /// Neither is FS-11 §2.7 (g) case 1's "no engine was ever produced" nor case 2's "the workbook
    /// never loaded": both of those refuse the rule and let the conversion finish, which is
    /// precisely what a cancelled run must not do.
    /// </summary>
    /// <param name="where">Which step raises it.</param>
    /// <remarks>
    /// <para>It leaves by <see cref="FormattingEvaluation.Prepare"/> rather than by
    /// <see cref="FormattingEvaluation.Create"/> because that is where the load now happens — and
    /// the <b>second</b> ask gets the same answer rather than a refusal, because the attempt is
    /// made once and its cancellation is not something a later rule may read as an unavailable
    /// engine.</para>
    /// <para><b>"The same answer" is asserted, not inferred from the exception type.</b> A load
    /// retried on the second ask meets the same cancelling step and throws the same type, so the
    /// two throws alone cannot tell the held answer from a second attempt. The attempts are counted
    /// instead: the source's calls on the first row, and <see cref="FakeRecalcEngine.Loads"/> —
    /// which counts the loads that threw for exactly this — on the second.</para>
    /// </remarks>
    [Theory]
    [InlineData("factory")]
    [InlineData("load")]
    public void A_cancellation_while_the_engine_is_being_created_is_not_an_unavailable_engine(string where)
    {
        using var engine = new FakeRecalcEngine
        {
            LoadFailure = static () => new OperationCanceledException(),
        };

        int asked = 0;

        EngineSource cancelling = (out string? _) =>
        {
            asked++;
            throw new OperationCanceledException();
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();

        using var evaluation = FormattingEvaluation.Create(
            where == "factory" ? cancelling : RecalcFixtures.Source(engine),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            RecalcProfile.Published,
            governor,
            RecalcFixtures.Unlimited());

        Should.Throw<OperationCanceledException>(
            () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _));

        Should.Throw<OperationCanceledException>(
            () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _),
            "the one attempt ended in a cancellation, and a second rule must not be told the "
            + "engine is unavailable — that refusal lets the conversion finish.");

        int attempts = where == "factory" ? asked : engine.Loads;
        attempts.ShouldBe(
            1,
            "and the second answer is the first attempt's, not a second attempt that happened to be "
            + "cancelled too.");

        evaluation.ExpressionEvaluator.ShouldBeNull(
            "(h) rule 1's object describes a run that finished. A cancelled run has none.");
    }

    /// <summary>
    /// The first <see cref="FormattingEvaluation.Prepare"/> is the point ownership of the engine
    /// transfers: on every other path the instance holds the engine and releases it in
    /// <see cref="FormattingEvaluation.Dispose"/>. A cancellation inside
    /// <see cref="IRecalcEngine.LoadWorkbook"/> is the one path where the fields never take it, so
    /// nothing else can ever release the engine the source just produced — and in a build carrying
    /// the phase 2a adapter that engine is <c>rendlio_recalc_v1_create</c>'s native handle.
    /// </summary>
    [Fact]
    public void A_cancellation_while_loading_the_workbook_still_releases_the_engine()
    {
        var engine = new FakeRecalcEngine
        {
            LoadFailure = static () => new OperationCanceledException(),
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();

        try
        {
            using var evaluation = FormattingEvaluation.Create(
                RecalcFixtures.Source(engine),
                RecalcFixtures.Workbook(),
                RecalcFixtures.ReferenceDate,
                DateSystem.Date1900,
                RecalcProfile.Published,
                governor,
                RecalcFixtures.Unlimited());

            engine.Loads.ShouldBe(
                0,
                "composing asks the source for nothing (FS-11 §2.7 (b)).");

            Should.Throw<OperationCanceledException>(
                () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _));

            engine.Disposed.ShouldBeTrue(
                "the load owns the engine the source produced from the moment it has it. The "
                + "instance's fields never take it on this path, so an engine left undisposed "
                + "here is a native handle nothing in the process can still reach — one per "
                + "cancelled conversion in a host that embeds Rendlio Sheets rather than shelling "
                + "out to the CLI.");
        }
        finally
        {
            engine.Dispose();
        }
    }

    /// <summary>
    /// The second point at which ownership can fail to transfer. The load reads the engine's
    /// identity once, and <c>SafeInfo</c> deliberately lets an
    /// <see cref="OperationCanceledException"/> out; by then
    /// <see cref="IRecalcEngine.LoadWorkbook"/> has already returned a handle, so what nothing can
    /// reach afterwards is the handle <b>and</b> the engine under it.
    /// </summary>
    /// <remarks>
    /// <para>An engine whose <c>Info</c> raises a cancellation is a shape FS-11 §4 does not describe,
    /// and no other test reaches it. It is asserted because it is the far side of the same
    /// ownership-transfer arm as the row above: the two exits are one step apart in
    /// <c>EnsureEngine</c>, and leaving one of them to a comment is how the first one came to be
    /// written without its release.</para>
    /// <para><b>The second ask is this arm's share of the one-attempt rule.</b> The load marks
    /// itself attempted before it starts, so a later rule finds it done whatever it produced — and
    /// after this cancellation it produced no engine, no handle and no refusal. Without the latch
    /// that cancellation sets, the second rule would reach the evaluation's
    /// <see cref="InvalidOperationException"/> for a state it calls a defect in itself, instead of
    /// the held answer the source's and the load's cancellations give in the theory above.</para>
    /// </remarks>
    [Fact]
    public void A_cancellation_reading_the_engines_identity_releases_the_handle_and_the_engine()
    {
        var engine = new FakeRecalcEngine
        {
            InfoFailure = static () => new OperationCanceledException(),
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();

        try
        {
            using var evaluation = FormattingEvaluation.Create(
                RecalcFixtures.Source(engine),
                RecalcFixtures.Workbook(),
                RecalcFixtures.ReferenceDate,
                DateSystem.Date1900,
                RecalcProfile.Published,
                governor,
                RecalcFixtures.Unlimited());

            Should.Throw<OperationCanceledException>(
                () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _));

            engine.Handle.ShouldNotBeNull();
            engine.Handle.Disposed.ShouldBeTrue(
                "the workbook loaded before the identity was read, so a handle exists — and no "
                + "evaluation was returned to carry it.");
            engine.Disposed.ShouldBeTrue(
                "and the engine holding that handle is in the same position.");

            Should.Throw<OperationCanceledException>(
                () => evaluation.Prepare(0, new CellRef(1, 4), Expression, out _),
                "the one attempt ended in a cancellation, and a second rule gets that answer again "
                + "rather than a fault for an engine the cancellation already released.");

            engine.Loads.ShouldBe(
                1,
                "and the answer is held, not re-earned: the second ask did not load the workbook again.");
        }
        finally
        {
            engine.Dispose();
        }
    }

    /// <summary>
    /// The third shape <see cref="FormattingEvaluation.Dispose"/> has to answer for, and the only
    /// one nothing else in this assembly reaches: FS-11 §2.7 (g) <b>case 2</b>'s instance, which
    /// holds an engine and <b>no</b> workbook handle. Case 1 holds neither and the ordinary
    /// instance holds both, so a <c>Dispose</c> that released the engine only where a handle
    /// existed — or a load that released it while still keeping the instance usable — would be
    /// green everywhere else on this branch.
    /// </summary>
    /// <remarks>
    /// This is the path a conversion takes when <c>load_workbook</c> faults, so the engine it leaks
    /// is one per workbook the shim could not load: a run that already went wrong once, in a host
    /// that embeds the package rather than shelling out to the CLI. The instance is the one that
    /// still reports the engine's identity ((h) rule 2), which is exactly why it has to be holding
    /// a live engine when it is handed back and a released one after it is disposed.
    /// </remarks>
    [Fact]
    public void The_evaluation_whose_workbook_never_loaded_still_releases_its_engine()
    {
        var engine = new FakeRecalcEngine
        {
            LoadFailure = static () => new InvalidOperationException("values plane truncated"),
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();

        try
        {
            FormattingEvaluation evaluation = Create(governor, engine);

            // The fault is raised by the first rule's load, not by the composition (FS-11 §2.7 (b)),
            // so the state under test is reached by asking rather than by constructing.
            evaluation.Prepare(0, new CellRef(1, 4), Expression, out _).ShouldBeNull();

            engine.Handle.ShouldBeNull("load_workbook faulted, so no handle was ever produced.");
            engine.Disposed.ShouldBeFalse(
                "(g) case 2 keeps the instance, and that instance owns the engine: releasing it "
                + "inside the load would leave the caller holding an evaluation that names an "
                + "engine already gone.");

            evaluation.Dispose();

            engine.Disposed.ShouldBeTrue(
                "Dispose releases the handle and then the engine; on this path there is no handle, "
                + "so the engine is the whole of what it holds.");
        }
        finally
        {
            engine.Dispose();
        }
    }

    /// <summary>
    /// FS-11 §2.7 (h) rule 2 makes null identity fields mean "no handle was ever produced". An
    /// engine that has a handle but cannot answer for itself is the nearest thing to that, and
    /// FS-09 §2 rule 4 forbids a placeholder in null's place — so the run continues, the rules are
    /// prepared and evaluated as usual, and only the two name fields are null.
    /// </summary>
    [Fact]
    public void An_engine_that_cannot_name_itself_reports_no_identity_and_keeps_running()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"))
        {
            InfoFailure = static () => new InvalidOperationException("ABI version query faulted"),
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        // After the ask, not before it: FS-11 §2.7 (b) creates the engine on the first rule, so a
        // null read here would be the deferral's null rather than the one (h) rule 2 is about.
        ExpressionEvaluation answered = evaluation.Evaluate(
            Prepare(evaluation),
            RecalcFixtures.Column(3),
            CancellationToken.None);

        evaluation.EngineIdentity.ShouldBeNull();

        answered.Disposition.ShouldBe(ExpressionDisposition.Evaluated);
        evaluation.ExpressionEvaluator.ShouldBe(
            new Rendlio.Report.ExpressionEvaluatorReport(null, null, 1, 1, 0, 0, 0));
    }

    /// <summary>
    /// FS-11 &#167;2.7 (b)'s "loaded once", read as the whole sentence it is: <b>one</b> engine and
    /// <b>one</b> handle per conversion, and <b>not before a rule asks for one</b>.
    /// </summary>
    /// <remarks>
    /// <para><b>The "not before" half is what this test is for, and nothing else observes it.</b>
    /// Composing eagerly costs a conversion the load of a ~37 MB library and the marshalling of its
    /// entire model across the C ABI, and a workbook stating no conditional formatting prepares no
    /// rule at all — so that whole cost is spent on a question nobody asks. (h) rule 1 then makes the
    /// report silent about it, because <see cref="FormattingEvaluation.ExpressionEvaluator"/> is
    /// absent when no rule needed the engine: there is no artefact in which an eager load differs
    /// from a deferred one, which is why it went unmeasured until it was looked for.</para>
    /// <para>The "once" half is asserted over five rules rather than one. FS-11 &#167;2.7 (b) puts one
    /// engine and one handle on a conversion, and a load moved to the first ask is the shape in
    /// which "per ask" becomes the easy mistake — five engines and five marshalled copies of the
    /// model would satisfy every other assertion in this assembly.</para>
    /// </remarks>
    [Fact]
    public void The_engine_is_created_on_the_first_rule_that_asks_and_only_then()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();

        int asked = 0;

        using var evaluation = FormattingEvaluation.Create(
            (out string? unavailableDetail) =>
            {
                unavailableDetail = null;
                asked++;
                return engine;
            },
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            FormattingPreflightTests.CertifyingProfile("WEEKDAY"),
            governor,
            RecalcFixtures.Unlimited());

        asked.ShouldBe(0, "composing is not an ask, and a conversion of a workbook with no "
            + "conditional formatting never gets any further than this line.");
        engine.Loads.ShouldBe(0, "and nothing has been marshalled across the ABI either.");
        evaluation.EngineIdentity.ShouldBeNull("there is no handle yet to have an identity.");
        evaluation.ExpressionEvaluator.ShouldBeNull(
            "(h) rule 1: absent when no rule needed the engine — which is also the reason the "
            + "eager load was invisible in every report it was paid for.");

        // Opening a rule handle is still not an ask: `Rule` asks nothing and counts nothing.
        PreparedRule opened = evaluation.Rule(0, new CellRef(1, 4));
        asked.ShouldBe(0);
        engine.Loads.ShouldBe(0);

        evaluation.Prepare(opened, Expression, out _).ShouldNotBeNull();

        for (int rule = 0; rule < 4; rule++)
        {
            evaluation.Prepare(0, new CellRef(1, 4), Expression, out _).ShouldNotBeNull();
        }

        asked.ShouldBe(1, "FS-11 §2.7 (b): one engine instance per conversion, not per rule.");
        engine.Loads.ShouldBe(1, "and one IWorkbookHandle per conversion, not per rule.");
        evaluation.EngineIdentity.ShouldBe(engine.Info);
        evaluation.ExpressionEvaluator.ShouldBe(
            new Rendlio.Report.ExpressionEvaluatorReport("fakecalc", "1.2.3", 5, 0, 0, 0, 0));
    }

    private static FormattingEvaluation Create(
        ResourceGovernor governor,
        FakeRecalcEngine engine,
        Func<int, bool>? spend = null) =>
        FormattingEvaluation.Create(
            RecalcFixtures.Source(engine),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            FormattingPreflightTests.CertifyingProfile("WEEKDAY"),
            governor,
            spend ?? RecalcFixtures.Unlimited());

    private static PreparedRuleExpression Prepare(FormattingEvaluation evaluation) =>
        evaluation.Prepare(0, new CellRef(1, 4), Expression, out _)
        ?? throw new InvalidOperationException("the preflight refused a certified function");
}
