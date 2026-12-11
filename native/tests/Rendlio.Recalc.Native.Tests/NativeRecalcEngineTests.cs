using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <see cref="NativeRecalcEngine"/> against the <b>real</b> <c>rendlio-recalc-shim</c> — FS-11 §4's
/// adapter contract and §5.2's C ABI, driven end to end.
/// </summary>
/// <remarks>
/// <para>Nothing here is a double. The whole point of this lane is that the managed side's reading
/// of the wire format, the buffer ownership, the status mapping and the clock binding are measured
/// against the library that ships, because every one of them is a claim about a foreign ABI that a
/// fake would restate rather than test.</para>
/// <para><b>One stated exception</b>, and it is the case the rule cannot cover:
/// <see cref="The_detail_for_a_library_that_will_not_load_names_no_path_from_the_runtimes_message"/>
/// puts a synthetic exception in front of <c>NativeRecalcEngine.LoadFailureDetail</c>, because
/// driving that arm for real means corrupting the very library every other test here loads. What it
/// measures is not the ABI but what this assembly PUBLISHES about a failure of it.</para>
/// </remarks>
public sealed class NativeRecalcEngineTests
{
    /// <summary>The Gantt header row's first day, 2026-09-10 — a Thursday.</summary>
    private const double Thursday1900 = 46_275;

    /// <summary>2026-09-12, a Saturday, so <c>WEEKDAY(…,2)</c> is 6.</summary>
    private const double Saturday1900 = 46_277;

    [Fact]
    public void The_shim_is_staged_where_FS11_5_3_puts_it()
    {
        string library = NativeShim.Require();

        // FS-11 §5.3's layout, laid down by the csproj's glob over artifacts/native/<rid>/ and
        // carried into this project's output by GetCopyToOutputDirectoryItems. Asserted as a PATH
        // shape rather than as "a file exists somewhere", because the resolver probes that shape
        // and a library that arrived flattened would load here and not in a shipped build.
        string expected = Path.Combine("runtimes", ShimLibrary.RuntimeIdentifiers()[0], "native");
        library.ShouldContain(expected);
        library.ShouldEndWith(ShimLibrary.FileName());
        new FileInfo(library).Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void An_engine_is_created_and_disposing_it_twice_is_one_destroy()
    {
        NativeRecalcEngine engine = NativeShim.Engine();

        engine.Info.ShouldNotBeNull();
        engine.Dispose();

        // Idempotent, and that is what keeps `using` inside a `try/finally` that also disposes
        // from turning into a second rendlio_recalc_v1_destroy on a freed Box.
        Should.NotThrow(engine.Dispose);
        Should.Throw<ObjectDisposedException>(() => engine.SupportedFunctions());
    }

    [Fact]
    public void The_engine_identity_is_the_version_cargo_lock_resolved()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();

        engine.Info.Name.ShouldBe("Formualizer");
        engine.Info.Version.ShouldBe(LockedVersion("formualizer-workbook"));
        engine.Info.AbiVersion.ShouldBe(NativeRecalcEngine.SupportedAbiVersion);
    }

    [Fact]
    public void The_engines_registry_is_a_superset_of_the_published_formatting_scope()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        RecalcProfile supported = engine.SupportedFunctions();

        RecalcProfile.Published
            .FunctionsMissingFrom(supported, RecalcProfile.FormattingScope)
            .ShouldBeEmpty();

        // THE CONTROL, and it earns its place differently now that phase 3e has populated the
        // formatting scope. It was written when the published document was EMPTY, which made
        // "nothing is missing" true of an engine with no functions at all; that particular
        // vacuity is gone. What it still buys is the other half of the superset rule — the
        // published scope is sixty-four names and the registry is four hundred, so measuring the
        // registry is what says the engine is REAL rather than merely wide enough for the promise.
        // A shim that answered with exactly the published sixty-four would satisfy the assertion
        // above and fail the count below.
        IReadOnlySet<string> registry = supported.FunctionsInScope(RecalcProfile.FormattingScope);
        registry.Count.ShouldBeGreaterThan(100);
        foreach (string function in new[] { "SUM", "AND", "OR", "IF", "WEEKDAY", "TODAY", "NOW" })
        {
            registry.ShouldContain(function);
        }

        // Both scopes carry the same list: the engine's registry is not partitioned by scope, and
        // populating one would make the superset assertion vacuous for the other.
        supported.FunctionsInScope(RecalcProfile.StrictV1Scope).Count.ShouldBe(registry.Count);
    }

    [Fact]
    public void The_registry_is_read_once_and_cached_per_instance()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();

        // FS-11 §4's rule: "queried once at startup and cached". Reference equality is the whole
        // of the claim — the document is built inside TryCreate, so both calls here are reads of
        // one field and neither reaches the ABI.
        ReferenceEquals(engine.SupportedFunctions(), engine.SupportedFunctions()).ShouldBeTrue();
    }

    [Fact]
    public void An_engine_that_reports_no_functions_is_refused_rather_than_answered()
    {
        // The seam TryCreate reads the registry through, driven with a payload no library on this
        // box produces — which is the point of reaching it directly. RE-1184: the shim answers OK
        // for an EMPTY registry (its function table is process-global and was, until this change,
        // built only by the first workbook load), so no status, no last_error and nothing else on
        // the wire distinguishes "this engine knows nothing" from a working one. The emptiness has
        // to be read as the fault it is, here, or it becomes the engine's cached answer.
        EngineInfo info = new("Formualizer", "0.9.3", NativeRecalcEngine.SupportedAbiVersion);

        RecalcEngineException refusal =
            Should.Throw<RecalcEngineException>(() => NativeRecalcEngine.RegistryFrom([], info));

        // Raised on Rendlio's side of the boundary, which is what NoStatus means: the call the
        // message names returned OK.
        refusal.Status.ShouldBe(RecalcEngineException.NoStatus);
        refusal.Message.ShouldContain("empty registry");
        refusal.Message.ShouldContain(ShimLibrary.BuildCommand);

        // The same answer in a different shape: a buffer of separators names no function either.
        Should.Throw<RecalcEngineException>(
            () => NativeRecalcEngine.RegistryFrom(Encoding.UTF8.GetBytes("\n\n"), info));

        // THE CONTROL. One name is a registry, so what the guard measures is emptiness rather than
        // "a payload this parser did not like" — without it the two assertions above would pass
        // against a member that refused everything.
        RecalcProfile one =
            NativeRecalcEngine.RegistryFrom(Encoding.UTF8.GetBytes("math\tSUM\n"), info);
        one.FunctionsInScope(RecalcProfile.FormattingScope).ShouldBe(["SUM"]);
        one.Engine.ShouldBe(info.Name);
        one.EngineVersion.ShouldBe(info.Version);
    }

    [Fact]
    public void The_runtime_registry_certifies_nothing_and_carries_no_profile_version()
    {
        // The document `SupportedFunctions()` hands out is the ENGINE's registry, and FS-11 §6 puts
        // the two things that would make it read as more than that on the PUBLISHED profile alone:
        // rule 3's "1.0 upwards" version, and rule 1's per-function fixture, whose absence is meant
        // to be "visible as a missing key". This member fills both slots deliberately — a literal
        // that is not a number, and an empty `CertifiedBy` — and gives its reasons in a comment
        // nothing read. A later hand filling the version slot with the engine's own, or with the
        // published document's, would publish a profile nobody issued and certify what nothing
        // measured, and every assertion in this lane would stay green through it: the superset rule
        // reads names, and `FunctionsInScope` is a set that reads names too.
        EngineInfo info = new("Formualizer", "0.9.3", NativeRecalcEngine.SupportedAbiVersion);

        RecalcProfile registry = NativeRecalcEngine.RegistryFrom(
            Encoding.UTF8.GetBytes("math\tSUM\ntext\tSUM\nlogical\tIF\nstat\tif\n"),
            info);

        registry.Schema.ShouldBe(RecalcProfile.SchemaId);
        registry.ClockBinding.ShouldBe(RecalcProfile.ReferenceDateClockBinding);

        // The slot that must not be a version. Both comparisons earn their place: the engine's own
        // version is what a reader filling the slot would reach for first, and the published
        // document's is what would turn an enumeration into a certification.
        registry.ProfileVersion.ShouldBe("runtime");
        registry.ProfileVersion.ShouldNotBe(info.Version);
        registry.ProfileVersion.ShouldNotBe(RecalcProfile.Published.ProfileVersion);

        IReadOnlyList<ProfileFunction> functions = registry.Scopes[RecalcProfile.FormattingScope];
        foreach (ProfileFunction function in functions)
        {
            function.ArgForms.ShouldBeEmpty();
            function.CertifiedBy.ShouldBeEmpty();
            function.Notes.ShouldBeEmpty();
        }

        // No exclusion claim in either shape: §6's excluded-by-design categories and structural
        // exclusions are the published document's, and an engine enumerating itself makes neither.
        registry.ExcludedByDesign.Count.ShouldBe(0);
        registry.StructuralExclusions.Count.ShouldBe(0);

        // And the parse rules the same comment states, measured on the LIST rather than through
        // `FunctionsInScope`: the namespace is dropped, a name two namespaces both register is one
        // function, and the match is case-insensitive. A set-valued accessor collapses all three,
        // so this is the only place they are observable at all.
        functions.Count.ShouldBe(2);
        functions[0].Name.ShouldBe("SUM");
        functions[1].Name.ShouldBe("IF");

        // THE CONTROL on the whole of the above: the shipped member hands out a document of this
        // shape too, so what is pinned is the adapter's answer and not a seam's private habit.
        using NativeRecalcEngine engine = NativeShim.Engine();
        RecalcProfile live = engine.SupportedFunctions();

        live.Schema.ShouldBe(RecalcProfile.SchemaId);
        live.ProfileVersion.ShouldBe("runtime");
        live.ClockBinding.ShouldBe(RecalcProfile.ReferenceDateClockBinding);
        live.ExcludedByDesign.Count.ShouldBe(0);
        live.StructuralExclusions.Count.ShouldBe(0);
        live.Scopes[RecalcProfile.FormattingScope][0].CertifiedBy.ShouldBeEmpty();
    }

    [Fact]
    public void The_registry_seam_refuses_a_null_payload_and_a_null_identity()
    {
        // Both are `TryCreate`'s own arguments one call down, and a null reaching the parse would
        // otherwise surface as a NullReferenceException inside the `catch (RecalcEngineException)`
        // that FS-11 §2.7 (g) case 1 relies on — i.e. as an exception escaping a member documented
        // never to throw for an unavailable engine.
        EngineInfo info = new("Formualizer", "0.9.3", NativeRecalcEngine.SupportedAbiVersion);

        Should.Throw<ArgumentNullException>(() => NativeRecalcEngine.RegistryFrom(null!, info))
            .ParamName.ShouldBe("payload");
        Should.Throw<ArgumentNullException>(
                () => NativeRecalcEngine.RegistryFrom(Encoding.UTF8.GetBytes("math\tSUM\n"), null!))
            .ParamName.ShouldBe("info");
    }

    [Fact]
    public void Preparing_reports_the_functions_used_and_where_the_relative_references_reach()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "AND(D$1>=$B2,D$1<$B2+$C2)");

        prepared.Refusal.ShouldBeNull();
        prepared.Functions.ShouldContain("AND");
        prepared.HasExternalRef.ShouldBeFalse();
        prepared.IsArrayFormula.ShouldBeFalse();
        prepared.HasStructuredRef.ShouldBeFalse();

        // FS-11 §4's RelativeExtent measures the RELATIVE parts only, "because absolute parts do
        // not shift". Every operand of the bar rule is pinned on the axis it would otherwise reach
        // on — `D$1` is absolute in its row, `$B2`/`$C2` in their column — so the whole extent is
        // the origin's own cell. That is the shape FS-11 §2.7 (c) row 9 reads as "this rule cannot
        // leave the sheet", and it is worth pinning precisely because it looks like an unset value.
        prepared.RelativeExtent.ShouldBe(RelativeExtent.None);

        // The control: an expression whose relative references DO reach, so the assertion above is
        // a measurement of this expression rather than of a member that is always zero.
        PreparedExpression reaching =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "SUM(B1:E3)>0");

        reaching.Refusal.ShouldBeNull();
        reaching.RelativeExtent.MinRowOffset.ShouldBe(-1);
        reaching.RelativeExtent.MaxRowOffset.ShouldBe(1);
        reaching.RelativeExtent.MinColOffset.ShouldBe(-2);
        reaching.RelativeExtent.MaxColOffset.ShouldBe(1);
    }

    [Fact]
    public void A_bare_cfRule_formula_is_read_as_a_formula_and_not_as_a_text_literal()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // A cfRule's `formula` element carries the expression with NO leading `=`, which is what
        // FS-11 §4 means by "verbatim from the file". Measured against the real library: without
        // the adapter's normalisation the engine's parser reads such a text as a STRING LITERAL —
        // it prepares with no refusal, reports no functions at all, and evaluates to the text
        // itself, which FS-04 §5.11's result coercion then reads as a rule matching nothing with
        // nothing reported anywhere. This is that failure, pinned from the outside.
        PreparedExpression bare =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "WEEKDAY(D$1,2)>5");

        bare.Refusal.ShouldBeNull();
        bare.Functions.ShouldContain("WEEKDAY");

        IReadOnlyList<EngineValue> values = engine.EvaluateExpressions(
            workbook, bare, [new CellRef(1, 4), new CellRef(1, 6)], NativeShim.Options(), CancellationToken.None);

        values.Count.ShouldBe(2);
        values[0].Kind.ShouldBe(EngineValueKind.Boolean);
        values[0].Boolean.ShouldBeFalse();
        values[1].Kind.ShouldBe(EngineValueKind.Boolean);
        values[1].Boolean.ShouldBeTrue();
    }

    [Fact]
    public void The_same_expression_written_with_a_leading_equals_prepares_identically()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression bare =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "WEEKDAY(D$1,2)>5");
        PreparedExpression prefixed =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "=WEEKDAY(D$1,2)>5");

        // The normalisation adds the character the engine's parser needs and changes nothing else:
        // a caller that already wrote the `=` is not given a second one.
        prefixed.Functions.ShouldBe(bare.Functions);
        prefixed.RelativeExtent.ShouldBe(bare.RelativeExtent);
        prefixed.Refusal.ShouldBeNull();
    }

    /// <summary>
    /// FS-11 §2.7 (c)'s engine-decided rows, each arriving as §4 rule 1's populated
    /// <see cref="ExpressionRefusal"/> rather than as an exception.
    /// </summary>
    /// <param name="formula">The expression, in the form a <c>cfRule</c> stores it.</param>
    /// <param name="kind">The cause FS-11 §2.7 (c) names for it.</param>
    /// <param name="subject">The identifier the refusal has to carry, or the empty string.</param>
    /// <remarks>
    /// The formula texts are <c>spec/fixtures/CF/expression-refused</c>'s own, row for row — its
    /// README states one per cause — so this suite and that fixture refuse the same inputs. Rows 1
    /// and 9 of that table are <b>not</b> here: row 1 (a real function outside the profile) and
    /// row 9's length cap are Rendlio's to decide (§4 rule 4) and belong to
    /// <c>FormattingEvaluation</c>, not to the engine.
    /// </remarks>
    [Theory]
    [InlineData("RAND()>0.5", ExpressionRefusalKind.ExcludedByDesign, "RAND")]
    [InlineData("INDIRECT(\"A\"&ROW())>0", ExpressionRefusalKind.ExcludedByDesign, "INDIRECT")]
    [InlineData("OFFSET($A$1,0,0)>0", ExpressionRefusalKind.ExcludedByDesign, "OFFSET")]
    [InlineData("[1]Sheet1!$A$1>0", ExpressionRefusalKind.ExternalReference, "")]
    [InlineData("SUM({1,2;3,4})>0", ExpressionRefusalKind.ArrayFormula, "")]
    [InlineData("Table1[Amount]>0", ExpressionRefusalKind.StructuredReference, "")]
    [InlineData("$A1>nosuchname", ExpressionRefusalKind.UnresolvableName, "nosuchname")]
    [InlineData("$A1>>2", ExpressionRefusalKind.ParserRejected, "")]
    public void Each_engine_decided_row_of_FS11_2_7_c_arrives_as_its_typed_refusal(
        string formula,
        ExpressionRefusalKind kind,
        string subject)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), formula);

        ExpressionRefusal refusal = prepared.Refusal.ShouldNotBeNull();
        refusal.Kind.ShouldBe(kind);
        if (subject.Length > 0)
        {
            refusal.Subject.ShouldBe(subject);
        }

        // §4 rule 1: "a non-null Refusal means the other members of the record are unspecified,
        // except RelativeExtent, which is (0, 0, 0, 0)".
        refusal.Detail.ShouldNotBeEmpty();
        prepared.RelativeExtent.ShouldBe(RelativeExtent.None);
        prepared.Functions.ShouldBeEmpty();

        // And a refused expression is never evaluated: FS-11 §4 rule 2 takes "a refusal-free
        // result of PrepareExpression", so asking anyway is an argument error and not a silent
        // batch of values FS-04 §5.1 would read as "this rule does not match this cell".
        Should.Throw<ArgumentException>(() => engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(2, 4)], NativeShim.Options(), CancellationToken.None));
    }

    /// <summary>
    /// A defined name whose reference carries a RELATIVE component is refused at preflight, by
    /// name — FS-11 <b>OPEN-22</b>, §2.7 (c) row 6.
    /// </summary>
    /// <param name="refersTo">The name's reference text, in the form <c>workbook.xml</c> stores it.</param>
    /// <param name="localSheetId">The sheet the name is local to, or <see langword="null"/>.</param>
    /// <remarks>
    /// <para>The shape is the Vertex42 Simple Gantt's, which draws its bars through three
    /// sheet-local names whose <c>refersTo</c> carries a relative row — <c>'Project schedule'!$E1</c>
    /// — and reads them from eight of its nine <c>expression</c> rules. Such a name is a different
    /// cell per referencing cell under one reading and the address as written under the other, and
    /// which holds is measured nowhere; OPEN-22's documented fallback is therefore to leave it
    /// unregistered so that its readers are refused.</para>
    /// <para><b>Preflight is the half under test, and it is the half that was wrong.</b> Every
    /// reference-valued name used to be registered in a variant the ad-hoc evaluation path does not
    /// resolve, so the name passed preflight with no refusal at all and <c>EvaluateExpressions</c>
    /// then faulted with <c>#NAME?</c> — after FS-04 §5.11 had already reported the rule as one that
    /// runs. A refusal here is what puts the identifier into W2502 instead of into a fault.</para>
    /// </remarks>
    [Theory]
    [InlineData("Gantt!$B2", null)]
    [InlineData("Gantt!B$2", null)]
    [InlineData("Gantt!$B2:$C$3", null)]
    [InlineData("Gantt!$B2", 0)]
    public void A_defined_name_with_a_relative_component_is_refused_by_name(
        string refersTo,
        int? localSheetId)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(Name("task_start", localSheetId, refersTo)), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");

        ExpressionRefusal refusal = prepared.Refusal.ShouldNotBeNull();
        refusal.Kind.ShouldBe(ExpressionRefusalKind.UnresolvableName);
        refusal.Subject.ShouldBe("task_start");

        // The refusal is the RULE's and never the sheet's: a rule that does not read the name still
        // prepares. Without this the assertion above would pass on a workbook that failed to load.
        engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=$B2").Refusal.ShouldBeNull();
    }

    /// <summary>
    /// The same refusal on the shim's FORMULA route: a name whose text FS-01 §4.6's grammar rejects,
    /// and whose value depends on the cell that reads it, is refused by name — FS-11 <b>OPEN-22</b>.
    /// </summary>
    /// <param name="text">The name's text, in the form <c>workbook.xml</c> stores it.</param>
    /// <param name="localSheetId">The sheet the name is local to, or <see langword="null"/>.</param>
    /// <remarks>
    /// A text the grammar rejects carries no areas, so <c>WriteDefinedNames</c> sends it as a formula
    /// and the shim evaluates it ONCE, at the first sheet's A1, and registers the answer for every
    /// reader. These rows are the ones whose answer depends on where they are read from: a relative
    /// reference inside arithmetic — the second row is a Gantt duration's shape — and the
    /// argument-less <c>ROW()</c> and <c>COLUMN()</c>. All four used to load silently, the first
    /// answering B2 from every row; the refusal is what puts the identifier into W2502.
    /// </remarks>
    [Theory]
    [InlineData("Gantt!$B2*1", null)]
    [InlineData("Gantt!$C2-Gantt!$B2+1", null)]
    [InlineData("ROW()", null)]
    [InlineData("COLUMN()", 0)]
    public void A_formula_valued_name_that_reads_its_reader_s_position_is_refused_by_name(
        string text,
        int? localSheetId)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(Formula("task_start", localSheetId, text)), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");

        ExpressionRefusal refusal = prepared.Refusal.ShouldNotBeNull();
        refusal.Kind.ShouldBe(ExpressionRefusalKind.UnresolvableName);
        refusal.Subject.ShouldBe("task_start");

        engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=$B2").Refusal.ShouldBeNull();
    }

    /// <summary>
    /// A reference-valued name written from its far corner denotes the ORDERED rectangle — FS-01
    /// §4.6, "the area as a <c>CellRange</c> whose corners are ordered".
    /// </summary>
    /// <param name="refersTo">The name's reference text: the same four cells, corners swapped.</param>
    /// <remarks>
    /// The managed grammar orders the corners, but the adapter sends the shim the TEXT, which the
    /// shim parses again. Built start-to-end as written, the engine read each of these as a range
    /// holding no cells: <c>SUM</c> answered 0, with no refusal and nothing reported.
    /// </remarks>
    [Theory]
    [InlineData("Gantt!$C$3:$B$2")]
    [InlineData("Gantt!$B$3:$C$2")]
    [InlineData("Gantt!$C$2:$B$3")]
    public void A_name_written_from_its_far_corner_denotes_the_ordered_rectangle(string refersTo)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(Name("task_range", null, refersTo)), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "SUM(task_range)");
        prepared.Refusal.ShouldBeNull();

        IReadOnlyList<EngineValue> values = engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(2, 4)], NativeShim.Options(), CancellationToken.None);

        // B2:C3 — both tasks' start days and lengths, so only the whole rectangle sums to this.
        values.ShouldHaveSingleItem().Kind.ShouldBe(EngineValueKind.Number);
        values[0].Number.ShouldBe(Thursday1900 + 3 + Saturday1900 + 5);
    }

    /// <summary>
    /// The other half of OPEN-22's rule: a fully ABSOLUTE reference-valued name resolves, and
    /// carries its value through evaluation rather than faulting there.
    /// </summary>
    /// <remarks>
    /// This is the regression. The name below is absolute in both components, so nothing about it
    /// is undecided — and it too answered <c>#NAME?</c> at evaluation until the shim began
    /// registering a reference-valued name in a variant the ad-hoc path resolves (ADR-019
    /// decision 4). Preflight said nothing was wrong, which is what made it invisible.
    /// </remarks>
    [Fact]
    public void An_absolute_defined_name_resolves_rather_than_faulting_at_evaluation()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(Name("task_start", null, "Gantt!$B$3")), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");

        prepared.Refusal.ShouldBeNull();
        prepared.NamesReferenced.ShouldBeEmpty();

        IReadOnlyList<EngineValue> answered = engine.EvaluateExpressions(
            workbook,
            prepared,
            [.. Enumerable.Range(4, 20).Select(static column => new CellRef(2, column))],
            NativeShim.Options(),
            CancellationToken.None);

        // `task_start` is B3, which holds the third of the twenty header days, so eighteen of them
        // are on or after it. The count is the address: a name resolving to an empty cell, to B2 or
        // to either task's length would make all twenty answer TRUE.
        answered.Count(static value => value.Kind == EngineValueKind.Boolean && value.Boolean)
            .ShouldBe(18);
    }

    /// <summary>
    /// A sheet-scoped name the shim refuses still SHADOWS a workbook-scoped name of the same
    /// identifier: a rule on its sheet that reads it is refused by name, never answered from the
    /// twin — FS-11 §3.2 step 3 under <b>OPEN-5</b>'s fallback, and <b>OPEN-22</b>'s refusal.
    /// </summary>
    /// <param name="text">The sheet-scoped name's text, as <c>workbook.xml</c> stores it.</param>
    /// <param name="isReference">
    /// Whether FS-01 §4.6's grammar reads <paramref name="text"/> as a reference union, which is
    /// what decides the shim's route for it.
    /// </param>
    /// <remarks>
    /// <para>The shim delivers a refusal by leaving the name unregistered, and a lookup made from a
    /// sheet that defines nothing falls through to the workbook scope. So with a workbook-scoped
    /// twin present the rule reads a name its reference does not denote by §3.2 step 3, and paints
    /// from it — no refusal and no fault. OPEN-5's fallback says the opposite in terms: "a
    /// resolution this document cannot justify refuses the rule per §2.7 (c) row 6 rather than
    /// guessing a binding".</para>
    /// <para><see cref="A_sheet_scoped_name_shadows_its_workbook_scoped_twin"/> is the control: a
    /// sheet-scoped name the shim does model shadows the same twin.</para>
    /// </remarks>
    [Theory]
    [InlineData("Gantt!$B2", true)]
    [InlineData("Gantt!$B2*1", false)]
    public void A_refused_sheet_scoped_name_still_shadows_its_workbook_scoped_twin(
        string text,
        bool isReference)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(
                isReference ? Name("task_start", 0, text) : Formula("task_start", 0, text),
                Name("task_start", null, "Gantt!$B$3")),
            CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");

        ExpressionRefusal refusal = prepared.Refusal.ShouldNotBeNull();
        refusal.Kind.ShouldBe(ExpressionRefusalKind.UnresolvableName);
        refusal.Subject.ShouldBe("task_start");
    }

    /// <summary>
    /// A sheet-scoped name shadows a workbook-scoped name of the same identifier for a rule on its
    /// sheet — FS-11 §3.2 step 3 — now that a reference-valued name resolves at all.
    /// </summary>
    /// <remarks>
    /// The control for
    /// <see cref="A_refused_sheet_scoped_name_still_shadows_its_workbook_scoped_twin"/>: a remedy
    /// that refused every name with a twin would pass that test and red this one. The count is the
    /// address — eighteen header days are on or after B3, and all twenty on or after the twin's
    /// B2.
    /// </remarks>
    [Fact]
    public void A_sheet_scoped_name_shadows_its_workbook_scoped_twin()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(Name("task_start", 0, "Gantt!$B$3"), Name("task_start", null, "Gantt!$B$2")),
            CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");
        prepared.Refusal.ShouldBeNull();

        HeaderDaysMatching(engine, workbook, prepared).ShouldBe(18);
    }

    /// <summary>
    /// A sheet-scoped name the shim refuses shadows its workbook-scoped twin on its own sheet and
    /// on no other — FS-11 §3.2 step 3's "for references made from that sheet".
    /// </summary>
    /// <remarks>
    /// The other control for
    /// <see cref="A_refused_sheet_scoped_name_still_shadows_its_workbook_scoped_twin"/>: a remedy
    /// that refused the identifier on every sheet would pass that test and red this one. The second
    /// sheet repeats the first one's grid, so the same rule read there answers from the twin on
    /// <c>Gantt!B3</c>: eighteen header days.
    /// </remarks>
    [Fact]
    public void A_refused_sheet_scoped_name_leaves_its_twin_to_every_other_sheet()
    {
        WorkbookModel grid = GanttGrid(
            Name("task_start", 0, "Gantt!$B2"), Name("task_start", null, "Gantt!$B$3"));
        Sheet other = grid.Sheets[0] with { Index = 1, SheetId = 2, Name = "Other" };

        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            grid with { Sheets = [.. grid.Sheets, other] }, CancellationToken.None);

        engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start")
            .Refusal.ShouldNotBeNull().Subject.ShouldBe("task_start");

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 1, new CellRef(2, 4), "D$1>=task_start");
        prepared.Refusal.ShouldBeNull();

        HeaderDaysMatching(engine, workbook, prepared).ShouldBe(18);
    }

    /// <summary>
    /// A sheet-scoped name the shim refuses shadows its workbook-scoped twin on the sheet that
    /// declares it when that sheet is not the first, and the first sheet still reads the twin —
    /// FS-11 §3.2 step 3 for a <c>localSheetId</c> other than 0.
    /// </summary>
    /// <remarks>
    /// The mirror of <see cref="A_refused_sheet_scoped_name_leaves_its_twin_to_every_other_sheet"/>.
    /// Every other test of the shadow declares the name on the first sheet, which is also the sheet
    /// the shim evaluates every formula-valued name from, so a shadow cast only by the first sheet's
    /// declarations would pass them all. Here the name is local to the second sheet and written
    /// relative to it: the rule there is refused by name, and the same rule on the first sheet
    /// answers from the twin on <c>Gantt!B3</c>, eighteen header days.
    /// </remarks>
    [Fact]
    public void A_refused_name_local_to_a_later_sheet_shadows_its_twin_there_and_not_on_the_first()
    {
        WorkbookModel grid = GanttGrid(
            Name("task_start", 1, "Other!$B2"), Name("task_start", null, "Gantt!$B$3"));
        Sheet other = grid.Sheets[0] with { Index = 1, SheetId = 2, Name = "Other" };

        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            grid with { Sheets = [.. grid.Sheets, other] }, CancellationToken.None);

        engine.PrepareExpression(workbook, 1, new CellRef(2, 4), "D$1>=task_start")
            .Refusal.ShouldNotBeNull().Subject.ShouldBe("task_start");

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");
        prepared.Refusal.ShouldBeNull();

        HeaderDaysMatching(engine, workbook, prepared).ShouldBe(18);
    }

    /// <summary>
    /// A formula-valued name that reads a sheet-scoped name the shim refuses is refused itself, by
    /// its own name, and is never evaluated against that name's workbook-scoped twin.
    /// </summary>
    /// <remarks>
    /// The shim evaluates a formula-valued name once, from the first sheet, and the
    /// <c>task_start</c> it reads there is the sheet-scoped one. The order below is the one a shim
    /// that noted each declaration only as it reached it would get wrong: the twin is registered
    /// before <c>task_end</c> is evaluated, and the sheet-scoped name comes after it. The shim reads
    /// every name before it registers any, so the order decides nothing.
    /// </remarks>
    [Fact]
    public void A_formula_valued_name_that_reads_a_refused_sheet_scoped_name_is_refused_by_name()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGrid(
                Name("task_start", null, "Gantt!$B$3"),
                Formula("task_end", null, "task_start+3"),
                Name("task_start", 0, "Gantt!$B2")),
            CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1<=task_end");

        ExpressionRefusal refusal = prepared.Refusal.ShouldNotBeNull();
        refusal.Kind.ShouldBe(ExpressionRefusalKind.UnresolvableName);
        refusal.Subject.ShouldBe("task_end");
    }

    /// <summary>
    /// A reference-valued name on a sheet whose name has to be QUOTED resolves on that sheet — the
    /// shape of the template FS-11 OPEN-22 is about, written absolute.
    /// </summary>
    /// <param name="sheet">The sheet's own name.</param>
    /// <param name="refersTo">The name's text: the sheet quoted, any apostrophe doubled.</param>
    /// <remarks>
    /// The shim looks a name's sheet up by the text the engine's parser hands back, so a sheet name
    /// that came back still quoted, or with its apostrophe still doubled, would find no sheet: the
    /// name would be "not a statically resolvable reference" and every rule reading it refused.
    /// </remarks>
    [Theory]
    [InlineData("Project schedule", "'Project schedule'!$B$3")]
    [InlineData("It's Here", "'It''s Here'!$B$3")]
    public void A_name_on_a_quoted_sheet_resolves_on_that_sheet(string sheet, string refersTo)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            GanttGridOn(sheet, Name("task_start", 0, refersTo)), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=task_start");
        prepared.Refusal.ShouldBeNull();

        HeaderDaysMatching(engine, workbook, prepared).ShouldBe(18);
    }

    /// <summary>
    /// A name read from one sheet resolves on the sheet its own text names, never on the reader's.
    /// </summary>
    /// <remarks>
    /// <c>Settings!B3</c> holds the tenth header day, so eleven of the twenty are on or after it.
    /// The same address on the reader's sheet holds the third, which would make it eighteen.
    /// </remarks>
    [Fact]
    public void A_name_resolves_on_the_sheet_its_text_names_rather_than_the_reader_s()
    {
        WorkbookModel grid = GanttGrid(Name("limit", null, "Settings!$B$3"));
        Sheet settings =
            NativeShim.Worksheet(1, 2, "Settings", [(3, 2, new CellValue.Number(Thursday1900 + 9))]);

        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            grid with { Sheets = [.. grid.Sheets, settings] }, CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(2, 4), "D$1>=limit");
        prepared.Refusal.ShouldBeNull();

        HeaderDaysMatching(engine, workbook, prepared).ShouldBe(11);
    }

    [Fact]
    public void A_formula_over_FS11_3_2_s_nesting_cap_is_a_structural_limit()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // `spec/fixtures/CF/expression-refused` row 10's shape: 65 nested IFs against §3.2's cap
        // of 64. ERR_LIMIT is its own status (§5.2) and its own row (§2.7 (c) row 8).
        string deep = string.Concat(Enumerable.Repeat("IF(TRUE,", 65))
            + "1"
            + string.Concat(Enumerable.Repeat(",0)", 65))
            + ">0";

        PreparedExpression prepared = engine.PrepareExpression(workbook, 0, new CellRef(2, 4), deep);

        ExpressionRefusal refusal = prepared.Refusal.ShouldNotBeNull();
        refusal.Kind.ShouldBe(ExpressionRefusalKind.StructuralLimit);
        refusal.Detail.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(DateSystem.Date1900, NativeShim.ReferenceSerial1900)]
    [InlineData(DateSystem.Date1904, NativeShim.ReferenceSerial1904)]
    public void TODAY_and_NOW_are_the_runs_reference_date_in_both_date_systems(
        DateSystem dateSystem,
        double serial)
    {
        // FS-11 §2.7 (d) binds both to R, and §3.5 makes NOW() that date at midnight — so the two
        // answer the same serial with no fractional part. The date system is what turns the date
        // into the number, which is why the same run answers 1,462 apart under the two epochs.
        using NativeRecalcEngine engine = NativeShim.Engine(dateSystem);
        WorkbookModel model = NativeShim.Workbook("Clock", dateSystem, (1, 1, new CellValue.Number(0)));
        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);

        foreach (string formula in new[] { "TODAY()", "NOW()" })
        {
            PreparedExpression prepared =
                engine.PrepareExpression(workbook, 0, new CellRef(1, 1), formula);
            prepared.Refusal.ShouldBeNull();

            IReadOnlyList<EngineValue> values = engine.EvaluateExpressions(
                workbook,
                prepared,
                [new CellRef(1, 1)],
                NativeShim.Options(dateSystem),
                CancellationToken.None);

            values.ShouldHaveSingleItem().Kind.ShouldBe(EngineValueKind.Number);
            values[0].Number.ShouldBe(serial);
        }
    }

    [Fact]
    public void Two_engines_and_two_runs_agree_bit_for_bit()
    {
        long[] First() => Bits();
        long[] Second() => Bits();

        long[] a = First();
        long[] b = Second();

        // FS-00 §3 R4's determinism, and FS-11 OPEN-9's documented fallback for what "equal"
        // means to a formatting-scope number: bit-identical. Compared as the 64 bits rather than
        // as doubles, because what consumes these is a comparison — a cfvo threshold, FS-04
        // §5.1's cmp — where a last-bit difference is a cell that takes a different colour.
        a.ShouldBe(b);
        a.Distinct().Count().ShouldBeGreaterThan(1, "the probe must produce more than one value");

        static long[] Bits()
        {
            using NativeRecalcEngine engine = NativeShim.Engine();
            using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

            List<long> bits = [];
            for (int run = 0; run < 2; run++)
            {
                PreparedExpression prepared =
                    engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "D$1/7");
                prepared.Refusal.ShouldBeNull();

                IReadOnlyList<EngineValue> values = engine.EvaluateExpressions(
                    workbook,
                    prepared,
                    [new CellRef(1, 4), new CellRef(1, 5), new CellRef(1, 6)],
                    NativeShim.Options(),
                    CancellationToken.None);

                bits.AddRange(values.Select(static value => BitConverter.DoubleToInt64Bits(value.Number)));
            }

            return [.. bits];
        }
    }

    [Fact]
    public void A_cancelled_token_is_observed_before_the_first_abi_call()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "D$1>0");

        using CancellationTokenSource source = new();
        source.Cancel();

        Should.Throw<OperationCanceledException>(() => engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(1, 4)], NativeShim.Options(), source.Token));

        // The engine is unharmed: a cancelled call leaves no half-consumed buffer and no wedged
        // handle behind, which is what makes FS-12 §9's checkpointing safe to do mid-rule.
        engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(1, 4)], NativeShim.Options(), CancellationToken.None)
            .ShouldHaveSingleItem();
    }

    [Fact]
    public void Cancellation_is_observed_between_batches_and_not_only_before_the_first()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "D$1>0");

        using CancellationTokenSource source = new();

        // The checkpoint is between ABI calls, so the cancellation has to happen between them to
        // be the thing under test. The list cancels the source as the LAST cell of the first call
        // is read, which puts the cancel strictly after that call is built and strictly before the
        // second call's checkpoint — no timer, no sleep and no race.
        CancellingCells cells = new(NativeRecalcEngine.CellsPerAbiCall * 3, source);

        Should.Throw<OperationCanceledException>(() => engine.EvaluateExpressions(
            workbook, prepared, cells, NativeShim.Options(), source.Token));

        // Exactly one call's worth of cells was read: the second checkpoint stopped the loop
        // before it built a second request.
        cells.Read.ShouldBe(NativeRecalcEngine.CellsPerAbiCall);
    }

    [Fact]
    public void Evaluating_a_large_text_payload_many_times_does_not_grow_the_process()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // Every response buffer is engine-allocated and freed only by rendlio_recalc_v1_free
        // (FS-11 §5.2). A payload sized so that FAILING to free it is unmistakable: 256 cells of
        // 4,000 characters is a megabyte of string pool per call, so the 300 calls below would
        // leak ~300 MB — an order of magnitude past the tolerance and past this box's noise.
        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "REPT(\"x\",4000)");
        prepared.Refusal.ShouldBeNull();

        CellRef[] batch = [.. Enumerable.Range(0, 256).Select(static at => new CellRef(1, 4 + (at % 20)))];

        // A warm-up, so the measurement excludes first-call JIT, the engine's own lazily built
        // registry and the managed heap reaching steady state — and, on its first pass, the
        // control this whole test rests on: each call really does carry a megabyte of string pool.
        // Without it a payload that quietly shrank to nothing would leak nothing and pass.
        for (int warm = 0; warm < 20; warm++)
        {
            IReadOnlyList<EngineValue> warmed = engine.EvaluateExpressions(
                workbook, prepared, batch, NativeShim.Options(), CancellationToken.None);

            if (warm == 0)
            {
                warmed.Count.ShouldBe(256);
                warmed[0].Kind.ShouldBe(EngineValueKind.Text);
                warmed[0].Text!.Length.ShouldBe(4_000);
            }
        }

        long before = Settled();

        // THE CONTROL, and this lane runs on two platforms: a counter that answered 0 — or any
        // number that does not move with the process — would make the assertion below pass on a
        // leak of any size, and it would pass quietly. A .NET process that has just loaded a
        // 16 MB cdylib and evaluated a megabyte of strings twenty times holds more than 16 MB
        // resident on either operating system, so a counter reporting less than that is not
        // measuring this process.
        before.ShouldBeGreaterThan(
            16L * 1024 * 1024,
            "Environment.WorkingSet answered "
            + before.ToString(CultureInfo.InvariantCulture)
            + " bytes, which cannot be this process's resident set — so the comparison below is "
            + "not measuring anything and would report no leak whatever the adapter did");

        for (int call = 0; call < 300; call++)
        {
            IReadOnlyList<EngineValue> values = engine.EvaluateExpressions(
                workbook, prepared, batch, NativeShim.Options(), CancellationToken.None);
            values.Count.ShouldBe(batch.Length);
        }

        long after = Settled();
        long grown = after - before;

        grown.ShouldBeLessThan(
            100L * 1024 * 1024,
            "300 calls × 1 MB of string pool grew the resident working set by "
            + (grown / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)
            + " MB; every RBuf is freed in a finally, so growth on this scale is a buffer the "
            + "adapter stopped handing back to rendlio_recalc_v1_free");
    }

    [Fact]
    public void TryCreate_reports_a_detail_and_no_engine_when_no_library_is_staged()
    {
        // FS-11 §2.7 (g) case 1, which is the ORDINARY state of a fresh checkout rather than an
        // error path: artifacts/native/ is git-ignored, the csproj's glob matches nothing, and the
        // managed side degrades. What it may never do is throw — FormattingEvaluation.Create's
        // factory would then have to describe the failure from a stack trace.
        DirectoryInfo empty = Directory.CreateTempSubdirectory("rendlio-recalc-absent");
        try
        {
            NativeRecalcEngine.TryCreate(
                NativeShim.Options(),
                empty.FullName,
                out NativeRecalcEngine? engine,
                out string? detail).ShouldBeFalse();

            // Disposed as well as asserted null: CA2000 reads an `out IDisposable` as an object
            // this scope owns, and the assertion alone does not tell it otherwise. A null
            // conditional is the honest way to say "there is nothing to release, and if that ever
            // stops being true this line is already where it is released".
            using (engine)
            {
                engine.ShouldBeNull();
            }

            detail.ShouldNotBeNull();
            detail.ShouldContain(ShimLibrary.FileName());
            detail.ShouldContain("tools/recalc-shim/build.ps1");

            // FS-11 §5.3's layout, named so a reader knows where to put the file — and named
            // RELATIVE to the application base, with the base itself absent. Since RE-1460 wired
            // the factory at both composition roots this string reaches the compat report as FS-04
            // §5.11's {reason}, and FS-00 §3 R4 makes a report a function of the input bytes and
            // the options alone: a probe root in it would make one file's report differ between two
            // machines, and would put a host path in a user-facing artefact FS-10 §7.1 keeps
            // every other path out of. Both halves, because either alone reads as the opposite
            // claim.
            detail.ShouldContain("runtimes/" + ShimLibrary.RuntimeIdentifiers()[0] + "/native/");
            detail.ShouldNotContain(empty.FullName);
        }
        finally
        {
            empty.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_detail_for_a_library_that_will_not_load_names_no_path_from_the_runtimes_message()
    {
        // The sibling of the test above, on the one arm no probe can reach: the file IS where the
        // layout wants it and the load fails anyway — a truncated artefact, the wrong architecture,
        // a shim built from sources that do not carry these symbols. Reaching it for real means
        // corrupting the library this lane's own build staged, so the three shapes go in front of
        // the composer directly and the runtime's messages below are written out by hand.
        //
        // WHY THE GUARD EXISTS. Since RE-1460 wired the factory at both composition roots this
        // string reaches the compat report as FS-04 §5.11's {reason}. On Unix the runtime's own
        // DllNotFoundException appends dlerror()'s text, and every entry of that begins with the
        // absolute path that was tried — so reporting `failure.Message` would put a host path into a
        // user-facing artefact FS-10 §7.1 keeps every other path out of, and would make one
        // file's report differ between two machines against FS-00 §3 R4. Windows' message for the
        // same exception names no path at all, so the leak is invisible to every Windows gate this
        // branch has (CONTRIBUTING.md, "Platform-sensitivity gate"), which is the second reason the
        // messages are literals here: the assertion then holds on either operating system.
        const string unixProbe =
            "Unable to load shared library 'rendlio_recalc_shim' or one of its dependencies. In "
            + "order to help diagnose loading problems, consider setting the LD_DEBUG environment "
            + "variable: /home/runner/work/rendlio/rendlio/tests/Rendlio.Recalc.Native.Tests/bin/"
            + "Debug/net10.0/librendlio_recalc_shim.so: cannot open shared object file: No such "
            + "file or directory";

        const string staged = "/opt/rendlio/runtimes/linux-x64/native/librendlio_recalc_shim.so";

        Exception[] shapes =
        [
            new DllNotFoundException(unixProbe),
            new EntryPointNotFoundException(
                "Unable to find an entry point named 'rendlio_recalc_v1_create' in DLL '"
                + staged + "'."),
            new BadImageFormatException("Bad IL format.", staged),
        ];

        foreach (Exception shape in shapes)
        {
            string detail = NativeRecalcEngine.LoadFailureDetail(shape);

            // What a reader can act on, every part of it this assembly's own.
            detail.ShouldContain(ShimLibrary.FileName());
            detail.ShouldContain("tools/recalc-shim/build.ps1");
            detail.ShouldContain(shape.GetType().Name);

            // And nothing of the runtime's. The whole message rather than only its paths, because
            // the decision is to carry NONE of it: dlerror() names every dependency it tried, which
            // includes paths under no directory this assembly could know to strip, so sanitising
            // was rejected in favour of composing the detail outright.
            detail.ShouldNotContain(shape.Message);
            detail.ShouldNotContain("/home/runner");
            detail.ShouldNotContain(staged);
        }
    }

    [Fact]
    public void A_library_staged_beside_the_assembly_is_found_and_the_rid_layout_is_preferred_to_it()
    {
        // FS-11 §5.3's layout is `runtimes/<rid>/native/`, and the resolver ALSO looks beside the
        // assembly — "a host that stages the library beside the assembly by hand is exactly the
        // deployment FS-11 §5.3 does not forbid". Nothing else reaches that arm: the lane's own
        // build stages the RID layout, so every other test here takes the first branch and the
        // fallback ships unexercised. Neither file below is ever loaded — TryResolvePath is a
        // probe, and what is measured is which path it answers with.
        DirectoryInfo root = Directory.CreateTempSubdirectory("rendlio-recalc-layout");
        try
        {
            string beside = Path.Combine(root.FullName, ShimLibrary.FileName());
            File.WriteAllBytes(beside, [0x00]);

            ShimLibrary.TryResolvePath(root.FullName, out string flattened, out string detail)
                .ShouldBeTrue();
            flattened.ShouldBe(beside);
            detail.ShouldBeEmpty();

            // And the order is the documented one — "most specific first". A host that has both
            // (a stray copy beside a real RID payload, which is what a half-finished publish
            // leaves) must load the one its RID names, or an x64 library would win on an arm64
            // host with nothing in the answer to show for it.
            string rid = Path.Combine(
                root.FullName, "runtimes", ShimLibrary.RuntimeIdentifiers()[0], "native");
            Directory.CreateDirectory(rid);
            string specific = Path.Combine(rid, ShimLibrary.FileName());
            File.WriteAllBytes(specific, [0x00]);

            ShimLibrary.TryResolvePath(root.FullName, out string chosen, out _).ShouldBeTrue();
            chosen.ShouldBe(specific);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_malformed_wire_buffer_is_a_fault_rather_than_a_crash()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // The property this pins is the shim's `guard`: "a panic is caught and becomes ERR_PANIC …
        // because a native library that unwinds into a .NET frame is undefined behaviour and one
        // that aborts takes the CLI down with no output, no compat report and none of FS-11 §3.7's
        // exit codes". A request the reader cannot make sense of is the cheapest way to reach the
        // boundary's own error handling from outside the crate. Reaching it is the test: were it
        // to abort, this process would die and no assertion below would report anything.
        foreach (byte[] corrupt in Malformed())
        {
            int status = engine.SendMalformedFormattingRequest(workbook, corrupt, out string detail);

            status.ShouldNotBe(0);
            status.ShouldBeOneOf(ShimAbi.ErrArgument, ShimAbi.ErrWire, ShimAbi.ErrEngine, ShimAbi.ErrPanic);
            detail.ShouldNotBeEmpty();
        }

        // And the engine is still answering afterwards, which is what separates "a fault" from "a
        // corrupted handle that happens not to have crashed yet".
        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "D$1>0");
        prepared.Refusal.ShouldBeNull();
    }

    [Fact]
    public void A_handle_from_another_engine_is_refused_rather_than_dereferenced()
    {
        using NativeRecalcEngine first = NativeShim.Engine();
        using NativeRecalcEngine second = NativeShim.Engine();

        using IWorkbookHandle workbook = first.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // A handle is an opaque pointer into ONE engine's state (FS-11 §4). Answering for another
        // engine's would read whatever that pointer happens to address — which on this ABI is a
        // live Box of a different type.
        Should.Throw<ArgumentException>(() =>
            second.PrepareExpression(workbook, 0, new CellRef(1, 4), "D$1>0"));
    }

    [Fact]
    public void A_token_from_another_workbook_is_refused_rather_than_silently_re_indexed()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle first = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);
        using IWorkbookHandle second = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(first, 0, new CellRef(1, 4), "D$1>0");

        // The token is an INDEX into one workbook handle's prepared table, so the same number
        // names a different expression in another workbook. Evaluating it there would paint the
        // wrong cells with no error anywhere — the one failure mode a positional opaque token has.
        Should.Throw<ArgumentException>(() => engine.EvaluateExpressions(
            second,
            prepared,
            [new CellRef(1, 4)],
            NativeShim.Options(),
            CancellationToken.None));
    }

    [Fact]
    public void Options_that_disagree_with_the_engines_frozen_clock_are_refused()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 4), "TODAY()");

        // FS-11 §3.5 binds TODAY()/NOW() at rendlio_recalc_v1_create, so a second reference date
        // handed in here would be read by nothing. Accepting it silently is what would put a date
        // on the page that no call ever used.
        var other = EvalOptions.For(
            NativeShim.ReferenceDate.AddDays(1), DateSystem.Date1900, ResourceLimits.Defaults);

        Should.Throw<ArgumentException>(() => engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(1, 4)], other, CancellationToken.None));
    }

    [Fact]
    public void A_workbook_whose_date_system_is_not_the_engines_is_refused()
    {
        using NativeRecalcEngine engine = NativeShim.Engine(DateSystem.Date1900);

        // FS-01 §4.4's two epochs are 1,462 days apart and the shim reads the system off the
        // workbook blob while TODAY() is bound to the instant `create` froze. A workbook loaded
        // under the other epoch would answer a serial four years from the date the run resolved,
        // with nothing in the answer to show for it.
        WorkbookModel other = NativeShim.Workbook(
            "Clock", DateSystem.Date1904, (1, 1, new CellValue.Number(0)));

        ArgumentException failure = Should.Throw<ArgumentException>(
            () => engine.LoadWorkbook(other, CancellationToken.None));

        failure.Message.ShouldContain("1,462");
    }

    [Fact]
    public void A_sheet_index_past_the_models_sheets_is_an_argument_error_and_not_a_wire_fault()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // The shim's own answer for a sheet it does not have is a WIRE fault, which is the right
        // shape for a corrupt blob and the wrong one for a caller's off-by-one.
        Should.Throw<ArgumentOutOfRangeException>(() =>
            engine.PrepareExpression(workbook, 1, new CellRef(1, 4), "D$1>0"));
    }

    [Fact]
    public void A_cached_error_the_engines_value_model_cannot_hold_is_a_named_fault()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();

        // FS-01 §4.3 names fourteen error kinds; FS-11 §5.2's wire format carries nine, and the
        // shim refuses an unknown code rather than folding it into a neighbour. The managed side
        // raises it first so the message names the cell — FS-11 OPEN-18 holds what a workbook
        // carrying one should cost.
        WorkbookModel model = NativeShim.Workbook(
            "Errors",
            DateSystem.Date1900,
            (3, 2, new CellValue.Error(CellError.Blocked)));

        RecalcEngineException failure = Should.Throw<RecalcEngineException>(
            () => engine.LoadWorkbook(model, CancellationToken.None));

        failure.Message.ShouldContain("Errors!B3");
        failure.Message.ShouldContain("Blocked");
        failure.Message.ShouldContain("OPEN-18");
    }

    [Theory]
    [InlineData("ParseFormula")]
    [InlineData("GetDependencies")]
    [InlineData("EvaluateClosure")]
    public void The_strict_v1_members_say_the_shim_does_not_export_them(string member)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(GanttGrid(), CancellationToken.None);

        // FS-11 §4 rule 5 requires every member of any engine behind the shim, and §5.2's
        // parse/dependencies/evaluate trio is M4's programme — "an absence rather than an
        // oversight" (ADR-019 §OPEN-E). What this build cannot do, it says.
        NotSupportedException failure = member switch
        {
            "ParseFormula" => Should.Throw<NotSupportedException>(
                () => engine.ParseFormula(workbook, 0, new CellRef(1, 1), "=1")),
            "GetDependencies" => Should.Throw<NotSupportedException>(
                () => engine.GetDependencies(workbook, new ParsedFormula([], false, false, false, new object()))),
            _ => Should.Throw<NotSupportedException>(() => engine.EvaluateClosure(
                workbook,
                new HashSet<CellRef>(),
                NativeShim.Options(),
                CancellationToken.None)),
        };

        failure.Message.ShouldContain("strict-v1");
        failure.Message.ShouldContain("rendlio_recalc_v1_");
    }

    /// <summary>
    /// A defined name built the way <c>WorkbookReader</c> builds one — through FS-01 §4.6's own
    /// grammar, so <see cref="DefinedName.IsReferenceUnion"/> is whatever a real parse makes it.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="localSheetId">The sheet the name is local to, or <see langword="null"/>.</param>
    /// <param name="refersTo">The reference text.</param>
    /// <returns>The name, with its parsed areas.</returns>
    /// <remarks>
    /// Hand-writing <c>Areas: []</c> here would be a different test: that flag is what
    /// <c>WriteDefinedNames</c> reads to choose between the shim's reference branch and its
    /// formula branch, and an empty list sends a reference text down the formula branch, which
    /// evaluates it once at A1 instead of registering its address — <see cref="Formula"/> is
    /// that route's builder. §4.6's grammar admits a relative component (<c>Sheet1!A1</c>
    /// parses), which is what puts the shapes this builds on the reference branch at all.
    /// </remarks>
    private static DefinedName Name(string name, int? localSheetId, string refersTo)
    {
        DefinedNameGrammar.TryParse(refersTo, out IReadOnlyList<NameArea>? areas).ShouldBeTrue(
            refersTo + " is not a reference union by FS-01 §4.6's grammar, so it would reach the "
            + "shim's formula branch and this test would not be testing what it says");

        return new DefinedName(name, localSheetId, refersTo, areas ?? []);
    }

    /// <summary>
    /// A defined name whose text FS-01 §4.6's grammar REJECTS, built as <c>WorkbookReader</c> builds
    /// one: no areas, so <c>WriteDefinedNames</c> sends it down the shim's formula branch.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="localSheetId">The sheet the name is local to, or <see langword="null"/>.</param>
    /// <param name="text">The name's text.</param>
    /// <returns>The name, with no areas.</returns>
    /// <remarks>
    /// <see cref="Name"/>'s mirror image, and its assertion is the mirror of that one's: a text the
    /// grammar accepted would reach the reference branch instead, and a test of the formula
    /// branch would then pass or fail for a reason that is not its own.
    /// </remarks>
    private static DefinedName Formula(string name, int? localSheetId, string text)
    {
        DefinedNameGrammar.TryParse(text, out _).ShouldBeFalse(
            text + " is a reference union by FS-01 §4.6's grammar, so it would reach the shim's "
            + "reference branch and this test would not be testing what it says");

        return new DefinedName(name, localSheetId, text, []);
    }

    /// <summary>
    /// The grid the Gantt template is built on — a twenty-day header at <c>D1:W1</c> and two
    /// tasks — as a values-only model rather than as a package.
    /// </summary>
    /// <param name="names">The workbook's defined names, if any.</param>
    /// <returns>The model, in the 1900 date system.</returns>
    /// <remarks>
    /// Written in code so the tests that are about the ADAPTER do not also depend on a fixture
    /// being parseable: the parity measurement against Excel's own saved values is
    /// <see cref="GanttParityTests"/>'s, and it reads the committed workbook.
    /// </remarks>
    private static WorkbookModel GanttGrid(params DefinedName[] names)
    {
        List<(int Row, int Column, CellValue Value)> cells = [];
        for (int day = 0; day < 20; day++)
        {
            cells.Add((1, 4 + day, new CellValue.Number(Thursday1900 + day)));
        }

        cells.Add((2, 2, new CellValue.Number(Thursday1900)));
        cells.Add((2, 3, new CellValue.Number(3)));
        cells.Add((3, 2, new CellValue.Number(Saturday1900)));
        cells.Add((3, 3, new CellValue.Number(5)));

        return NativeShim.Workbook(
            DateSystem.Date1900, [NativeShim.Worksheet(0, 1, "Gantt", cells)], names);
    }

    /// <summary><see cref="GanttGrid"/>, on a sheet with a name of the caller's choosing.</summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="names">The workbook's defined names, if any.</param>
    /// <returns>The model, in the 1900 date system.</returns>
    private static WorkbookModel GanttGridOn(string sheet, params DefinedName[] names)
    {
        WorkbookModel grid = GanttGrid(names);
        return grid with { Sheets = [grid.Sheets[0] with { Name = sheet }] };
    }

    /// <summary>
    /// How many of <see cref="GanttGrid"/>'s twenty header days a prepared rule answers TRUE for,
    /// read along <c>D2:W2</c> — the count the tests over that grid read as an address.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="workbook">The loaded grid.</param>
    /// <param name="prepared">The rule, prepared at <c>D2</c>.</param>
    /// <returns>The number of TRUE answers.</returns>
    private static int HeaderDaysMatching(
        NativeRecalcEngine engine,
        IWorkbookHandle workbook,
        PreparedExpression prepared) =>
        engine.EvaluateExpressions(
                workbook,
                prepared,
                [.. Enumerable.Range(4, 20).Select(static column => new CellRef(2, column))],
                NativeShim.Options(),
                CancellationToken.None)
            .Count(static value => value.Kind == EngineValueKind.Boolean && value.Boolean);

    /// <summary>Request blobs the shim's reader must refuse, each broken a different way.</summary>
    /// <returns>The blobs.</returns>
    private static IEnumerable<byte[]> Malformed()
    {
        // Wrong magic.
        yield return [0xDE, 0xAD, 0xBE, 0xEF, 0, 0, 0, 0];

        // Right magic, nothing after it.
        yield return [0x52, 0x52, 0x46, 0x31];

        // Right magic, a sheet index and an anchor, then an expression kind the format does not
        // define.
        yield return [0x52, 0x52, 0x46, 0x31, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0x7F];

        // Right magic, EXPR_TEXT, and a string length that runs past the end of the buffer.
        yield return [0x52, 0x52, 0x46, 0x31, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0x00, 0xFF, 0xFF, 0xFF, 0x7F];

        // Empty.
        yield return [];
    }

    /// <summary>The version <c>native/rendlio-recalc-shim/Cargo.lock</c> resolved a crate to.</summary>
    /// <param name="crate">The crate name.</param>
    /// <returns>The version.</returns>
    /// <remarks>
    /// Read from the lock rather than transcribed, for the reason the crate's own
    /// <c>the_reported_engine_version_is_the_one_cargo_lock_resolved</c> gives: a dependency bump
    /// that left the reported identity behind would put a false engine version in every compat
    /// report, which FS-11 §2.7 (e) makes part of what "identical options" means.
    /// </remarks>
    private static string LockedVersion(string crate)
    {
        string lockFile = Path.Combine(
            NativeShim.RepoRoot, "native", "rendlio-recalc-shim", "Cargo.lock");

        List<string> versions = [];
        foreach (string block in File.ReadAllText(lockFile).Split("[[package]]", StringSplitOptions.None))
        {
            string? name = null;
            string? version = null;
            foreach (string line in block.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("name = ", StringComparison.Ordinal))
                {
                    name = trimmed["name = ".Length..].Trim('"');
                }
                else if (trimmed.StartsWith("version = ", StringComparison.Ordinal))
                {
                    version = trimmed["version = ".Length..].Trim('"');
                }
            }

            if (string.Equals(name, crate, StringComparison.Ordinal) && version is not null)
            {
                versions.Add(version);
            }
        }

        return versions.ShouldHaveSingleItem();
    }

    /// <summary>
    /// The physical memory this process holds, after the managed heap has settled.
    /// </summary>
    /// <returns>Bytes.</returns>
    /// <remarks>
    /// <para><b><see cref="Environment.WorkingSet"/> and not
    /// <c>Process.PrivateMemorySize64</c>, because this lane runs on both platforms</b> —
    /// <c>linux-gate.ps1 native</c> here and the <c>native-lane</c> job in CI. Private bytes is a
    /// Windows counter; on Linux the same property is answered from the process's <em>virtual</em>
    /// size, which counts address space the runtime reserved and never touched, so the number it
    /// returns there is both far larger than the leak and free to move without one. Working set is
    /// resident memory on both — Win32's <c>WorkingSetSize</c> and procfs's RSS — which is the
    /// quantity this test is actually about.</para>
    /// <para>It sees the leak this test looks for because the shim <em>writes</em> every buffer it
    /// allocates: a megabyte of string pool per call is a megabyte of touched pages, resident until
    /// <c>rendlio_recalc_v1_free</c> returns them. The counter can be trimmed under memory pressure
    /// and that direction is a missed leak rather than a false alarm, which is the right way round
    /// for a test whose failure has to mean something.</para>
    /// </remarks>
    private static long Settled()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        return Environment.WorkingSet;
    }

    /// <summary>
    /// A cell list that cancels a token as the last cell of the first ABI call is read.
    /// </summary>
    /// <remarks>
    /// The one way to place a cancellation strictly <em>between</em> two ABI calls without a timer
    /// or a sleep: the adapter reads each call's cells through the indexer while building that
    /// call's request, so index <c>CellsPerAbiCall − 1</c> is the last read of the first call and
    /// the checkpoint that follows it belongs to the second.
    /// </remarks>
    private sealed class CancellingCells : IReadOnlyList<CellRef>
    {
        private readonly CancellationTokenSource _source;

        internal CancellingCells(int count, CancellationTokenSource source)
        {
            Count = count;
            _source = source;
        }

        /// <summary>How many indices the adapter actually read.</summary>
        internal int Read { get; private set; }

        /// <inheritdoc/>
        public int Count { get; }

        /// <inheritdoc/>
        public CellRef this[int index]
        {
            get
            {
                Read++;
                if (Read == NativeRecalcEngine.CellsPerAbiCall)
                {
                    _source.Cancel();
                }

                return new CellRef(1, 4 + (index % 20));
            }
        }

        /// <inheritdoc/>
        public IEnumerator<CellRef> GetEnumerator()
        {
            for (int index = 0; index < Count; index++)
            {
                yield return this[index];
            }
        }

        /// <inheritdoc/>
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
