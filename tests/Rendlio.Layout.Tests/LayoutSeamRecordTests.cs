using System.Reflection;
using System.Runtime.CompilerServices;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The behavioural half of the seam: value equality, immutability, the one documented exception to
/// each, and <see cref="RenderOptions"/>'s argument contract.
/// </summary>
/// <remarks>
/// <c>Fs03SeamContractTests</c> pins the shapes against FS-03 §13; these pin what the shapes
/// <em>do</em>. Both matter to a front landing in parallel: a member that is silently mutable, or a
/// record whose equality skips a member, is a bug that appears in whichever child happens to compare
/// or cache one of these — long after the change that caused it.
/// </remarks>
public sealed class LayoutSeamRecordTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>
    /// Every record this assembly exports, with a canonical argument vector — §13's nine, the ones
    /// FS-04's evaluation module publishes into the same assembly (§3's warning row and per-run
    /// context, §5's three plans, §6's claim and composed format, and §7's emitted pair), and §14's
    /// layer-7 seam (the frame transform and the plan request).
    /// The vectors are written
    /// out rather than generated so that the perturbation sweep below reads as data: each one is one
    /// plausible instance, and no value coincides with another of the same type in the same vector
    /// (which would make a transposition invisible).
    /// </summary>
    private static readonly (Type Type, object?[] Arguments)[] Records =
    [
        (typeof(ColMetric), [7, 56.25, false]),
        (typeof(RowMetric), [3, 15.0, false, true]),
        (typeof(SheetGrid), [Array.Empty<ColMetric>(), Array.Empty<RowMetric>(), 48.0, 15.0, 7]),
        (typeof(MarginsPt), [50.4, 50.5, 54.0, 54.5, 21.6, 21.7]),
        (typeof(PageSlice), [0, 1, 2, 3, 40, 5, 11, true, false]),
        (typeof(SheetPageMap), [4, "Sheet1", true, 9]),
        (typeof(HeaderFooterSpec),
            ["oh", "of", "eh", "ef", "fh", "ff", false, true, true, false]),

        // §13.1's probe record. The two ints differ (a page number is not a sheet index), and so do
        // all three doubles — a scale of 0.75 and two origins that are neither each other nor a
        // round number — because a transposed pair inside a same-typed group is what a positional
        // record makes easy and this sweep exists to catch. The grid and the slice are non-empty
        // instances rather than the empty ones SheetGrid's own vector uses: Perturb has to be able
        // to move a member of each, and a grid with no columns has none to move.
        (typeof(ProbePage),
        [
            3,
            4,
            "Rows",
            new SheetGrid([new ColMetric(1, 108.75, false)], [new RowMetric(1, 30.0, false, false)], 48.0, 15.0, 7),
            new PageSlice(0, 1, 2, 47, 90, 1, 4, true, false),
            0.75,
            50.4,
            54.5,
        ]),
        (typeof(ResolvedPageSetup),
        [
            595.28,
            841.89,
            false,
            100,
            1,
            2,
            new MarginsPt(50.4, 50.5, 54.0, 54.5, 21.6, 21.7),
            true,
            false,
            PageOrder.OverThenDown,
            true,
            false,
            ErrorDisplay.Dash,
            1,
            true,
            HeaderFooterSpec.Defaults,
        ]),

        // FS-04's records. FS-00 §4 puts conditional-format evaluation in LAYOUT, so they are
        // exported from this assembly and are swept by the same three tests as §13's own.
        (typeof(CfWarning), ["W2599", WarningSeverity.Error, "a template with one hole: {0}"]),

        // §5.7's per-run context. Not the 1900 default, and not the deterministic reference date:
        // a vector built from either would pass a constructor that ignored its arguments.
        (typeof(CfEvaluationContext), [new DateOnly(2024, 1, 17), DateSystem.Date1904]),

        // §5.11's one seam record. Its flag is `true` because FS-04 §5.11's whole-rule shape is the
        // one an unavailable engine produces, and a vector stating the default would not perturb.
        //
        // `CfExpressionAsk` and `CfPreparedExpression` are NOT here, and the reason is the shape
        // rather than an omission: FS-11 §4 makes the engine's parse the engine's own, so both are
        // abstract and an implementation carries its state on its own subclass. A type a consumer
        // cannot construct has no canonical vector to state and no compiler-generated equality to
        // sweep — see the sealed-or-abstract arm of the immutability test below, which is what
        // covers them instead.
        (typeof(CfExpressionRefusal), ["function INDIRECT is outside the formatting profile", true]),
        // FS-04 §5.8's colour is on the vector rather than left to its default: a member the
        // canonical instance never states is a member the equality sweep below cannot perturb.
        (typeof(CfFacetClaim), [CfFacet.Fill, Rule(2), DxfRecord.None, Rgba.FromRgb(1, 2, 3)]),
        // Five arguments since FS-04 §5.9 landed: the two bounds are §4's resolutions with the
        // barMax ≤ barMin guard already applied, so a vector states them apart from the value and
        // apart from each other.
        (typeof(CfDataBarPlan), [Rule(3), Bar(), 12.5, -3.5, 47.5]),

        // §5.10's `idx` and the glyph it names are two of this record's five members, and the
        // vector states an idx that is neither 0 nor the set's last position — a perturbation of
        // either that compiled but did not take part in equality would otherwise be invisible.
        (typeof(CfIconPlan), [Rule(4), Icons(), 13.5, 1, "circle-yellow"]),
        (typeof(CfResolvedFacets),
        [
            (CfRule[])[Rule(5)],
            (CfFacetClaim[])[new CfFacetClaim(CfFacet.FontBold, Rule(6), DxfRecord.None)],
            new CfDataBarPlan(Rule(7), Bar(), 14.5, -3.5, 47.5),
            new CfIconPlan(Rule(8), Icons(), 15.5, 2, "circle-green"),
            true,
        ]),

        // §7's EmitResolved pair. The address is off the diagonal — row 6, column 4 — because both
        // members of CellRef are ints and a transposed pair on the diagonal is invisible; and the
        // facets are a non-empty instance, since CfResolvedFacets.None is a singleton and a vector
        // built from it could not tell a member that took part in equality from one that did not.
        (typeof(CfResolvedCell),
        [
            new CellRef(6, 4),
            new CfResolvedFacets(
                [Rule(9)],
                [new CfFacetClaim(CfFacet.Fill, Rule(9), DxfRecord.None)],
                DataBar: null,
                Icon: null,
                SuppressTextOps: false),
        ]),

        // FS-04 §6's composed format. Its eleven members are §6's eleven facets in CfFacet order,
        // and eight of them come in same-typed groups — three booleans, two colours, four edges —
        // which is exactly the shape a `with` expression can write into the wrong slot. No two
        // members of a group share a value here, apart from the booleans, where only two values
        // exist.
        (typeof(CfCellFormat),
        [
            true,
            false,
            true,
            UnderlineKind.SingleAccounting,
            Rgba.FromRgb(0x11, 0x22, 0x33),
            Rgba.FromRgb(0x44, 0x55, 0x66),
            new BorderEdge(BorderStyle.Hair, Rgba.FromRgb(0x77, 0x88, 0x99)),
            new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0xAA, 0xBB, 0xCC)),
            new BorderEdge(BorderStyle.Medium, Rgba.FromRgb(0xDD, 0xEE, 0xFF)),
            new BorderEdge(BorderStyle.Thick, null),
            "0.000",
        ]),

        // §14's layer-7 seam (RE-1163). FrameTransform is the assembly's first exported record
        // STRUCT — three doubles, none of them equal to another, because a transposed origin pair
        // is exactly what a positional record makes easy and this sweep exists to catch, and a
        // scale that happened to equal an origin would hide a member read in place of another.
        (typeof(FrameTransform), [50.4, 54.5, 0.75]),

        // Its request. The sheet and the frame are model values rather than stand-ins: what a
        // painter is handed has to compare by what it IS, and a request that had quietly started
        // comparing a Sheet by reference would pass a sweep built over two placeholders.
        (typeof(ChartFramePlanRequest),
        [
            TestSheets.Of([TestSheets.PlainRow(1, TestSheets.Text("A1", "x"))], name: "Frames"),
            new DrawingFrame(
                DrawingFrameKind.GraphicFrame,
                GraphicFrameContent.Chart,
                new DrawingAnchor(
                    DrawingAnchorKind.OneCell,
                    new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 3, RowOffsetEmu: 0),
                    To: null,
                    Position: null,
                    new EmuVector(1_428_750, 762_000)),
                "Chart 1",
                Hidden: false,
                ChartPartName: "xl/charts/chart1.xml",
                ImagePartName: null,
                PictureSource.None,
                Content: null,
                PrintsWithSheet: true),
            new IrRect(112.5, 580.0, 168.75, 160.0),
            new ReportLocation("Frames", "B3", "Chart 1"),
        ]),
    ];

    [Fact]
    public void The_canonical_vectors_cover_every_record_the_module_publishes()
    {
        // The sweeps below are only as good as this list, and a list written by hand is a list a new
        // seam type gets left out of. So the expectation is derived from the assembly: every exported
        // record has to be swept, with exactly two named exclusions.
        //
        // LayoutResult's first member is a DocumentIr, which needs a whole IR to construct, so it is
        // exercised by hand in its own test below. RenderOptions is not a positional record — it
        // validates, so it has a hand-written constructor — and it has its own tests for the same
        // reason.
        //
        // LayoutInputs is the third, since RE-989 widened it to public for the orchestrator that
        // composes it. It is not a seam VALUE: two of its nine members are the conversion's live
        // FS-06 objects — a FontResolver, and a TextShaper that owns unmanaged HarfBuzz faces and is
        // IDisposable — so a "canonical vector" for it is not data but a font stage, and the
        // perturbation sweep below would build two more of them per member and dispose none. Nor is
        // it FS-03 §13's: the sketch does not declare it, which is why Fs03SeamContractTests' own
        // census does not expect it either. What the sweeps would have covered it for is covered
        // anyway — the sealed-and-immutable test below takes every exported type with no exclusions
        // at all, and the engine's own suite drives a real instance of it end to end.
        //
        // The filter is "is a record", and it used to be spelled "not an interface, not an enum"
        // because that was the same set while this assembly held §13's eight records and nothing
        // else. FS-04's evaluation module (FS-00 §4 puts CF in LAYOUT) publishes two static tables,
        // a service class and a singleton beside its five records, and none of those four has a
        // public constructor at all — so the canonical vector this test demands, and the
        // member-by-member equality sweep it feeds, are unsatisfiable for them rather than merely
        // unwritten. They are not thereby unswept: the sealed-and-immutable test below takes every
        // exported type with no exclusions at all, which is the half of this contract a type
        // without compiler-generated equality has. And narrowing cannot make this census vacuous —
        // a filter that matched nothing would leave `published` empty against a Records table that
        // is not, and fail here naming every row of it.
        //
        // A static class is one of the shapes the filter drops, and §4's LayoutWarnings — the
        // module's published warning table (FS-09 §6) — is one of them rather than a name in
        // `excluded`: the sweep constructs an instance, perturbs one member and compares, and a
        // type with no instance has none of that to answer. It is not thereby unpinned. Its rows
        // are checked against FS-03's own markdown by Fs03WarningTableTests, which is the gate an
        // entry in `excluded` would have quietly replaced with nothing.
        string[] excluded = [nameof(LayoutResult), nameof(RenderOptions), nameof(LayoutInputs)];

        string[] published =
        [
            .. typeof(ILayoutEngine).Assembly.GetExportedTypes()
                .Where(IsRecord)
                .Select(static type => type.Name)
                .Where(name => !excluded.Contains(name, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        Records.Select(static record => record.Type.Name).Order(StringComparer.Ordinal)
            .ShouldBe(published);

        foreach ((Type type, object?[] arguments) in Records)
        {
            arguments.Length.ShouldBe(
                type.GetConstructors().ShouldHaveSingleItem().GetParameters().Length,
                customMessage: type.Name);
        }
    }

    [Fact]
    public void Every_seam_record_compares_by_value_over_all_of_its_members()
    {
        // A record that lost its `record`-ness, or gained a member excluded from equality, would
        // still compile everywhere. The sweep perturbs one member at a time, so it fails naming the
        // member rather than the type.
        foreach ((Type type, object?[] arguments) in Records)
        {
            object first = Construct(type, arguments);
            object second = Construct(type, arguments);

            first.ShouldBe(second, customMessage: type.Name);
            first.GetHashCode().ShouldBe(second.GetHashCode(), customMessage: type.Name);
            ReferenceEquals(first, second).ShouldBeFalse(type.Name);

            ParameterInfo[] parameters = type.GetConstructors().Single().GetParameters();
            for (int index = 0; index < arguments.Length; index++)
            {
                object?[] perturbed = [.. arguments];
                perturbed[index] = Perturb(parameters[index].ParameterType, arguments[index]);

                Construct(type, perturbed).ShouldNotBe(
                    first,
                    customMessage: $"{type.Name}.{parameters[index].Name} does not take part in "
                        + "equality: two instances differing only in it compared equal.");
            }
        }
    }

    [Fact]
    public void Every_seam_type_is_sealed_and_every_property_is_get_only_or_init_only()
    {
        // §13 declares every record `sealed`, and a settable member would let a page's geometry be
        // edited after the decision that produced it was reported — FS-00 §3 R2 records deviations
        // "at the moment of decision", which is only meaningful if the decision cannot move
        // afterwards. `init` counts as immutable: it is reachable only from an object initializer or
        // a `with` expression, both of which produce a NEW instance.
        //
        // `abstract` is the one alternative to `sealed`, and it is admitted for what it buys rather
        // than as a loosening: FS-11 §4 makes a prepared expression's parse the engine's own, so
        // FS-04 §5.11's two seam handles are abstract with no public constructor and the
        // implementation subclasses them to carry its state. A consumer still cannot instantiate
        // one, cannot subclass one into the module's own call paths with any state this contract
        // reads, and — because the property sweep below runs over every exported type with no
        // exclusions — cannot find a settable member on one either. What `sealed` adds beyond that
        // is nothing this contract states, and the alternative shapes are the two the seam's own
        // remarks reject: an `object` payload no compiler checks, or a per-rule map the evaluator
        // keys by handle and never empties.
        List<string> offenders = [];
        foreach (Type type in typeof(ILayoutEngine).Assembly.GetExportedTypes())
        {
            if (type.IsInterface || type.IsEnum)
            {
                continue;
            }

            (type.IsSealed || type.IsAbstract).ShouldBeTrue(type.Name);

            if (type.IsAbstract)
            {
                type.GetConstructors().ShouldBeEmpty(
                    $"{type.Name} is abstract, so its constructors are protected: a public one would "
                    + "let a consumer construct a seam handle the evaluator did not produce.");
            }

            foreach (PropertyInfo property in type.GetProperties(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public))
            {
                if (property.SetMethod is { } setter && !IsInitOnly(setter))
                {
                    offenders.Add($"{type.Name}.{property.Name}");
                }
            }

            // A public field would sidestep the properties entirely, and the record's own generated
            // members are the only fields these types have any business holding.
            type.GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Select(field => $"{type.Name}.{field.Name}")
                .ShouldBeEmpty();
        }

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void The_record_filter_matches_every_record_shape_and_no_hand_written_one()
    {
        // `IsRecord` is the whole width of what the census above is allowed to skip, and this
        // assembly cannot exercise it: every one of its exported records is a `sealed record`
        // CLASS, so each arm of the predicate covers for the other. Measured — disabling either
        // arm on its own, one at a time, leaves the assembly at 220/220. The shapes are therefore
        // written out here, so the arm that only a record struct reaches has something that
        // reaches it before the first record struct is declared rather than after.
        IsRecord(typeof(RecordClass)).ShouldBeTrue(nameof(RecordClass));
        IsRecord(typeof(DerivedRecordClass)).ShouldBeTrue(nameof(DerivedRecordClass));
        IsRecord(typeof(SealedRecordClass)).ShouldBeTrue(nameof(SealedRecordClass));
        IsRecord(typeof(RecordClassPrintingItself)).ShouldBeTrue(nameof(RecordClassPrintingItself));
        IsRecord(typeof(RecordStruct)).ShouldBeTrue(nameof(RecordStruct));
        IsRecord(typeof(ReadOnlyRecordStruct)).ShouldBeTrue(nameof(ReadOnlyRecordStruct));

        IsRecord(typeof(NotARecordClass)).ShouldBeFalse(nameof(NotARecordClass));
        IsRecord(typeof(NotARecordStruct)).ShouldBeFalse(nameof(NotARecordStruct));

        // The four the narrowing actually drops, and the two kinds it must never drop.
        IsRecord(typeof(CfTextFold)).ShouldBeFalse(nameof(CfTextFold));
        IsRecord(typeof(CfEvaluator)).ShouldBeFalse(nameof(CfEvaluator));
        IsRecord(typeof(CfWarning)).ShouldBeTrue(nameof(CfWarning));
        IsRecord(typeof(SheetGrid)).ShouldBeTrue(nameof(SheetGrid));

        // The compiler facts the two arms rest on, asserted rather than assumed, because they are
        // the reason there are two. A record struct has no `with`-clone to generate, so `<Clone>$`
        // is absent and only the second arm reaches it. `PrintMembers` survives a hand-written
        // ToString — the compiler suppresses the synthesized ToString, not the member that feeds
        // it — which is what lets the second arm carry every shape on its own. If a future
        // compiler moves either fact, this says so here rather than by quietly widening what the
        // census skips.
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        typeof(RecordStruct).GetMethod("<Clone>$", Any).ShouldBeNull();
        typeof(RecordStruct).GetMethod("PrintMembers", Any).ShouldNotBeNull();
        typeof(RecordClassPrintingItself).GetMethod("PrintMembers", Any).ShouldNotBeNull();
    }

    [Fact]
    public void Every_exported_type_the_record_filter_drops_is_one_no_canonical_vector_could_describe()
    {
        // Narrowing the filter to "is a record" rests entirely on the claim that what it stops
        // requiring a vector from could never have supplied one: `GetConstructors().Single()` is
        // unsatisfiable for a static class and for a class whose only constructor is private, so
        // those four were unwritten because they were unwritable. As a comment that holds only
        // until an exported plain class with a public constructor lands — it would be silently
        // exempt from both equality sweeps, and nothing would say so. Asserted here, it has to be
        // given a vector or argued for.
        Type[] dropped =
        [
            .. typeof(ILayoutEngine).Assembly.GetExportedTypes()
                .Where(static type => !type.IsInterface && !type.IsEnum && !IsRecord(type)),
        ];

        // Non-vacuity, without a hand-kept list of names: every FS-04 child publishes more of both
        // kinds, so the set is asserted to be non-empty, never to be a particular four.
        dropped.ShouldNotBeEmpty(
            "the filter drops nothing at all, so the assertion below is vacuous — either every "
            + "exported type is now a record, or IsRecord has started matching everything.");

        // LayoutEngine is the one exempt name, and the argument is not that it could not carry a
        // vector but that a vector would say nothing about it: it is the STAGE — behaviour, with one
        // private field and no member to perturb — where every other type here is a value the stage
        // produces or consumes. Its equality is reference equality and correctly so; two engines
        // built over one LayoutInputs are two engines. What this census exists to catch is a value
        // type slipping in as a plain class and escaping both equality sweeps, and the check that
        // LayoutEngine does not escape is the sealed-and-immutable test above, which excludes
        // nothing. RE-989 made it public — the one keyword its own remarks reserved for the change
        // that wires the orchestrator.
        dropped.Where(static type => type.GetConstructors().Length > 0)
            .Select(static type => type.Name)
            .ShouldBe(
                [nameof(LayoutEngine)],
                "an exported non-record with a public constructor is skipped by the canonical-vector "
                + "census for no stated reason. The narrowing skips types that COULD NOT bring a "
                + "vector; this one could. Add it to Records, or say here why it is exempt.");
    }

    [Fact]
    public void SheetGrids_two_lists_compare_by_reference_as_every_record_collection_does()
    {
        // Not a defect and not fixable — it is what the compiler generates for a collection member —
        // but it is a trap a child caching grids would fall into, so it is written down here and in
        // SheetGrid's own remarks. FS-08 §6 carries the same caveat for DocumentIr and answers it the
        // same way: compare documents by their canonical JSON, never by record equality.
        ColMetric[] cols = [new ColMetric(1, 48.0, false)];
        RowMetric[] rows = [new RowMetric(1, 15.0, false, false)];

        var shared = new SheetGrid(cols, rows, 48.0, 15.0, 7);
        var alsoShared = new SheetGrid(cols, rows, 48.0, 15.0, 7);
        var equalContent = new SheetGrid(
            [new ColMetric(1, 48.0, false)],
            [new RowMetric(1, 15.0, false, false)],
            48.0,
            15.0,
            7);

        shared.ShouldBe(alsoShared);
        shared.ShouldNotBe(equalContent);

        // The elements themselves do compare by value, which is what makes a hand-written
        // element-wise comparison in a child straightforward.
        shared.Cols[0].ShouldBe(equalContent.Cols[0]);
        shared.Rows[0].ShouldBe(equalContent.Rows[0]);
    }

    [Fact]
    public void LayoutResult_carries_the_IR_and_the_page_maps_and_compares_by_value()
    {
        // §13's LayoutResult, exercised by hand because its first member needs an IR. The IR here is
        // the emptiest legal document: this is a test about the pairing, not about FS-08.
        var ir = new DocumentIr("1.0", new IrMeta("0.0.0", new string('0', 64), true, null), [], [], []);
        SheetPageMap[] maps = [new SheetPageMap(0, "Sheet1", true, 2)];

        var result = new LayoutResult(ir, maps);

        result.Ir.ShouldBeSameAs(ir);
        result.PageMaps.ShouldBeSameAs(maps);
        result.ShouldBe(new LayoutResult(ir, maps));
        result.ShouldNotBe(new LayoutResult(ir, []));
    }

    [Fact]
    public void HeaderFooterSpecs_Defaults_are_the_four_defaults_section_11_1_states()
    {
        // The reason this instance exists: FS-03 §11.1's defaults are not the schema's zero for two
        // of the four, and Rendlio.Model.PrintSettings deliberately leaves them null because "FS-03
        // owns the defaults". So FS-03 is read as the oracle for all four.
        string section = Section(RepoPaths.Text(Fs03), "### 11.1 ", "### 11.2 ");

        section.ShouldContain("`differentFirst`, `differentOddEven` (both default false)");
        section.ShouldContain("`scaleWithDoc` (default true)");
        section.ShouldContain("`alignWithMargins` (default true)");

        HeaderFooterSpec defaults = HeaderFooterSpec.Defaults;

        defaults.DifferentFirst.ShouldBeFalse();
        defaults.DifferentOddEven.ShouldBeFalse();
        defaults.ScaleWithDoc.ShouldBeTrue();
        defaults.AlignWithMargins.ShouldBeTrue();

        // And §11.3's reading of an absent section, which is what makes six empty strings the right
        // value rather than six nulls.
        RepoPaths.Text(Fs03).ShouldContain("Empty string = no header/footer");
        foreach (string sectionText in (string[])
        [
            defaults.OddHeader,
            defaults.OddFooter,
            defaults.EvenHeader,
            defaults.EvenFooter,
            defaults.FirstHeader,
            defaults.FirstFooter,
        ])
        {
            sectionText.ShouldBeEmpty();
        }

        // One shared instance, so §11.1's four values are written down once.
        HeaderFooterSpec.Defaults.ShouldBeSameAs(defaults);
    }

    [Fact]
    public void The_default_page_order_is_the_one_section_6_4_calls_the_default()
    {
        // §6.4 names its default in words, so the enum's first member is checkable rather than a
        // convention. A ResolvedPageSetup built without naming an order must paginate the way a file
        // that states no @pageOrder does.
        Section(RepoPaths.Text(Fs03), "### 6.4 ", "### 6.5 ")
            .ShouldContain("downThenOver (default)");

        default(PageOrder).ShouldBe(PageOrder.DownThenOver);

        // ErrorDisplay's first member is §13's, and §5.5 lists `displayed` first as the pass-through
        // case; the FS calls it no default in so many words, so this pins the code's own choice.
        default(ErrorDisplay).ShouldBe(ErrorDisplay.Displayed);
    }

    [Fact]
    public void RenderOptions_round_trips_its_seven_values_and_compares_by_value()
    {
        string[] sheets = ["Summary", "Data"];
        var options = new RenderOptions(
            deterministic: true,
            referenceDateTime: new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            culture: CultureSpec.EnUs,
            inputFileName: "invoice.xlsx",
            sheets: sheets,
            title: "Q3",
            watermark: true);

        options.Deterministic.ShouldBeTrue();
        options.ReferenceDateTime.ShouldBe(new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc));
        options.Culture.ShouldBeSameAs(CultureSpec.EnUs);
        options.InputFileName.ShouldBe("invoice.xlsx");
        options.Sheets.ShouldBeSameAs(sheets);
        options.Title.ShouldBe("Q3");
        options.Watermark.ShouldBeTrue();

        options.ShouldBe(new RenderOptions(
            true,
            new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "invoice.xlsx",
            sheets,
            "Q3",
            watermark: true));
        options.ShouldNotBe(new RenderOptions(
            false,
            new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "invoice.xlsx",
            sheets,
            "Q3",
            watermark: true));
    }

    [Fact]
    public void The_five_later_rows_default_to_the_readings_their_own_FS_states()
    {
        // §4.3's "all visible worksheets in workbook order", FS-08 §3's "null means use the
        // filename stem", a run that passed no --active-sheet, and one that passed no --range. Stated as a test rather than left to the
        // signature, because these defaults are what every existing caller — this front's four
        // goldens included — is silently constructed under.
        var defaulted = new RenderOptions(true, default, CultureSpec.EnUs, "invoice.xlsx");

        defaulted.Sheets.ShouldBeNull();
        defaulted.Title.ShouldBeNull();
        defaulted.Watermark.ShouldBeFalse();
        defaulted.ActiveSheetIndex.ShouldBeNull();
        defaulted.PrintRanges.ShouldBeEmpty();

        // And the shape that makes them defaults: one public constructor, whose last five
        // parameters are optional. A second constructor, or a required parameter, would be the
        // source break FS-14 §7 rule 3's reasoning exists to avoid.
        ParameterInfo[] parameters = typeof(RenderOptions).GetConstructors().ShouldHaveSingleItem().GetParameters();

        parameters.Length.ShouldBe(9);
        parameters.Take(4).ShouldAllBe(static parameter => !parameter.IsOptional);
        parameters.Skip(4).ShouldAllBe(static parameter => parameter.IsOptional);
    }

    [Fact]
    public void An_empty_input_file_name_is_a_value_and_not_a_missing_one()
    {
        // FS-09 §2 omits input.fileName for a stdin run and §11.2's row says &F is "empty if
        // withheld", so this is the withheld case and it has to construct.
        var withheld = new RenderOptions(false, default, CultureSpec.EnUs, string.Empty);

        withheld.InputFileName.ShouldBeEmpty();
        RepoPaths.Text(Fs03).ShouldContain("empty if withheld");
    }

    [Fact]
    public void RenderOptions_refuses_a_null_culture_a_null_file_name_and_a_null_sheet_name()
    {
        // These arrive from outside this assembly — the orchestrator maps FS-10's flags onto them —
        // so the nullable annotation is advice at that call site and not a guarantee here.
        Should.Throw<ArgumentNullException>(() =>
                new RenderOptions(false, default, null!, "in.xlsx"))
            .ParamName.ShouldBe("culture");

        Should.Throw<ArgumentNullException>(() =>
                new RenderOptions(false, default, CultureSpec.EnUs, null!))
            .ParamName.ShouldBe("inputFileName");

        // The third is guarded for the opposite reason to the first two: a null NAME inside the
        // selection would surface NOWHERE. §4.3's filter asks each visible sheet whether the
        // selection holds its name, and no sheet name is null, so the entry would quietly select
        // nothing and the run would write a document one sheet short with nothing in the report to
        // explain it.
        Should.Throw<ArgumentNullException>(() =>
                new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", sheets: ["Summary", null!]))
            .ParamName.ShouldBe("sheets");

        // A null LIST is the documented default and not a missing value, so it must construct —
        // the same distinction the empty InputFileName above turns on.
        new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", sheets: null).Sheets.ShouldBeNull();
        new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", sheets: []).Sheets.ShouldBeEmpty();
    }

    [Fact]
    public void RenderOptions_refuses_a_negative_active_sheet_a_selection_stated_twice_and_a_null_range()
    {
        // The three guards FS-10's two selection flags and its --range brought with them, and they
        // are the constructor's whole defence on the FS-14 LIBRARY path: a host that embeds the
        // engine never goes through ConvertOptionsReader, so the argv-level refusals
        // (SelectionRefusal, TryReadRanges) answer none of this. The same division the CLI's
        // --split-sheets guards are split across, one seam down.

        // FS-10 §2 resolves the flag from WorkbookModel.ActiveTab, which is an index — so a
        // negative one is a wiring fault rather than a selection of nothing, and saying so here is
        // what keeps it from being resolved against Sheet.Index and silently selecting no sheet.
        Should.Throw<ArgumentOutOfRangeException>(() =>
                new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", activeSheetIndex: -1))
            .ParamName.ShouldBe("activeSheetIndex");

        // FS-10 OPEN-24: two selections, and no section says which wins. Stated with a VALID index,
        // deliberately — with a negative one the guard above would fire first and this row would
        // assert nothing about the pair.
        Should.Throw<ArgumentException>(() =>
                new RenderOptions(
                    false,
                    default,
                    CultureSpec.EnUs,
                    "in.xlsx",
                    sheets: ["Summary"],
                    activeSheetIndex: 0))
            .ParamName.ShouldBe("activeSheetIndex");

        // An EMPTY selection is still a selection stated: `sheets: []` is not `sheets: null`, and
        // the row above this one already turns on that distinction.
        Should.Throw<ArgumentException>(() =>
                new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", sheets: [], activeSheetIndex: 0))
            .ParamName.ShouldBe("activeSheetIndex");

        // A null RANGE is guarded for the reason a null sheet name is: it would surface nowhere.
        // FS-03 §4.1 asks each selected sheet whether an override names it, so a null entry would
        // quietly leave that sheet on its stored _xlnm.Print_Area — the file's rectangle printed
        // for a run that asked for another one, with nothing in the report saying so.
        Should.Throw<ArgumentNullException>(() =>
                new RenderOptions(
                    false,
                    default,
                    CultureSpec.EnUs,
                    "in.xlsx",
                    printRanges:
                    [
                        new NameArea("Data", NameAreaKind.Rectangle, new CellRange(new CellRef(1, 1), new CellRef(2, 2))),
                        null!,
                    ]))
            .ParamName.ShouldBe("printRanges");

        // The documented defaults, which must construct: index 0 is a real sheet, a null range list
        // is "no --range" rather than a missing value, and both arrive that way from every caller
        // that passes neither flag.
        new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", activeSheetIndex: 0)
            .ActiveSheetIndex.ShouldBe(0);
        new RenderOptions(false, default, CultureSpec.EnUs, "in.xlsx", printRanges: null)
            .PrintRanges.ShouldBeEmpty();
    }

    [Fact]
    public void RenderOptions_equality_covers_all_nine_of_its_members()
    {
        // The perturbation sweep above names RenderOptions as one of its two exclusions, because it
        // is the one seam type that is not a positional record — it validates, so it has a
        // hand-written constructor and nine hand-written get-only properties. That is exactly the
        // shape where a member can be left out of equality: the positional records get theirs from
        // the compiler, this one gets it from the compiler agreeing that nine backing fields exist.
        // Add a tenth property with a field the constructor never assigns, or narrow one to a
        // computed getter, and the type keeps compiling while two different option sets compare
        // equal — which a child caching a layout by its options would then serve from cache.
        //
        // The sweep's own words: "an unperturbed member is a member whose equality is unasserted".
        // Each member is perturbed here on its own.
        string[] sheets = ["Summary"];
        NameArea[] ranges = [new("Summary", NameAreaKind.Rectangle, new CellRange(new CellRef(1, 1), new CellRef(4, 2)))];
        var baseline = new RenderOptions(
            deterministic: false,
            referenceDateTime: new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            culture: CultureSpec.EnUs,
            inputFileName: "invoice.xlsx",
            sheets: sheets,
            title: "Q3",
            watermark: false,

            // Null rather than an index, because --active-sheet and --sheets may not both be
            // stated (FS-10 OPEN-24) and the constructor refuses the pair — so the baseline this
            // sweep perturbs has to state one of them, and `sheets` is the one every other
            // perturbation carries.
            activeSheetIndex: null,
            printRanges: ranges);

        RenderOptions[] perturbed =
        [
            new(true, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName, sheets, baseline.Title, baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime.AddSeconds(1), baseline.Culture, baseline.InputFileName, sheets, baseline.Title, baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime, EnGb, baseline.InputFileName, sheets, baseline.Title, baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName + "-perturbed", sheets, baseline.Title, baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName, null, baseline.Title, baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName, sheets, baseline.Title + "-perturbed", baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName, sheets, baseline.Title, !baseline.Watermark, baseline.ActiveSheetIndex, baseline.PrintRanges),

            // activeSheetIndex's perturbation drops `sheets`, because the constructor refuses the
            // two together — so this row differs from the baseline in two members rather than one.
            // That is still a perturbation of THIS member: the row exists to catch an
            // ActiveSheetIndex left out of equality, and a difference that equality can see through
            // either member is one equality can see.
            new(baseline.Deterministic, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName, null, baseline.Title, baseline.Watermark, 3, baseline.PrintRanges),
            new(baseline.Deterministic, baseline.ReferenceDateTime, baseline.Culture, baseline.InputFileName, sheets, baseline.Title, baseline.Watermark, baseline.ActiveSheetIndex, []),
        ];

        perturbed.Length.ShouldBe(
            typeof(RenderOptions).GetConstructors().ShouldHaveSingleItem().GetParameters().Length,
            customMessage: "One perturbation per constructor parameter; a member added to "
                + $"{nameof(RenderOptions)} needs one here rather than being left unasserted.");

        string[] names =
        [
            .. typeof(RenderOptions).GetConstructors().Single().GetParameters()
                .Select(static parameter => parameter.Name!),
        ];

        for (int index = 0; index < perturbed.Length; index++)
        {
            perturbed[index].ShouldNotBe(
                baseline,
                customMessage: $"{nameof(RenderOptions)}.{names[index]} does not take part in "
                    + "equality: two instances differing only in it compared equal.");
        }

        // And the other direction, so the sweep is not passing because every construction differs:
        // two built from the same nine values are equal and hash alike. `sheets` and `printRanges`
        // are the SAME list instances in both, deliberately — both members take part in equality by
        // reference, which is the trait the type documents and ConvertOptions and DocumentIr share,
        // so the rows above that perturb them are what pin their participation and this row is what
        // pins that participation is not an accidental inequality.
        var same = new RenderOptions(false, baseline.ReferenceDateTime, CultureSpec.EnUs, "invoice.xlsx", sheets, "Q3", watermark: false, activeSheetIndex: null, printRanges: ranges);
        same.ShouldBe(baseline);
        same.GetHashCode().ShouldBe(baseline.GetHashCode());
        ReferenceEquals(same, baseline).ShouldBeFalse();

        // The reference trait itself, stated rather than implied: two equal lists are two values
        // here. A consumer needing the other reading has FS-10 §7.1's canonical form. Asserted for
        // both list members, because `printRanges` arrived after the trait was stated and an
        // `IReadOnlyList<T>` is exactly the shape whose equality a reader assumes is structural.
        new RenderOptions(false, baseline.ReferenceDateTime, CultureSpec.EnUs, "invoice.xlsx", ["Summary"], "Q3", watermark: false, activeSheetIndex: null, printRanges: ranges)
            .ShouldNotBe(baseline);

        new RenderOptions(false, baseline.ReferenceDateTime, CultureSpec.EnUs, "invoice.xlsx", sheets, "Q3", watermark: false, activeSheetIndex: null, printRanges: [ranges[0]])
            .ShouldNotBe(baseline);
    }

    [Fact]
    public void Fit_mode_off_is_a_null_target_and_is_not_the_unconstrained_zero()
    {
        // §13 spells these two int? and §5.3 gives the two absent-ish readings different meanings,
        // which is the whole reason the nullability is in the sketch: step 1 — "@fitToPage ≠ true:
        // s = clamp(...). Done." — is fit mode OFF, where @fitToWidth has no meaning at all, and
        // step 2's `0` is fit mode ON with that axis unconstrained. A child that read null as 0
        // would run the fit search on a sheet whose file asked for a fixed scale.
        //
        // Six children construct this record and none of them can construct the off case wrongly if
        // it is pinned; nothing else in the suite builds one, because the canonical vector above is
        // in fit mode.
        string scale = Section(RepoPaths.Text(Fs03), "### 5.3 ", "### 5.4 ");
        scale.ShouldContain("@fitToPage` ≠ true");
        scale.ShouldContain("`0` means that axis is unconstrained");

        ResolvedPageSetup fitModeOff = FitTargets(null, null);

        fitModeOff.FitToWidth.ShouldBeNull();
        fitModeOff.FitToHeight.ShouldBeNull();

        // The distinction the two FS sentences draw, as an assertion: off is not unconstrained.
        fitModeOff.ShouldNotBe(FitTargets(0, 0));
        fitModeOff.ShouldNotBe(FitTargets(1, 1));
        FitTargets(0, 0).ShouldNotBe(FitTargets(1, 1));

        // §5.3 keys the branch on one flag, so the pair is either both null or neither — stated in
        // ResolvedPageSetup's own remarks. Nothing enforces it (the sketch is a plain record), so
        // this pins that the type can express both halves of the pair and that they compare apart.
        FitTargets(null, null).ShouldBe(fitModeOff);
        FitTargets(1, null).ShouldNotBe(FitTargets(1, 1));
    }

    [Fact]
    public void LayoutResults_IR_takes_part_in_equality_as_well_as_its_page_maps()
    {
        // The pairing test above perturbs PageMaps and leaves Ir fixed, so Ir's participation was
        // unasserted — and it is the member that matters most: FS-00 §3 R1 sends Ir to the emitters
        // and nothing else, so two results carrying different documents must never compare equal.
        var meta = new IrMeta("0.0.0", new string('0', 64), true, null);
        var first = new DocumentIr("1.0", meta, [], [], []);
        var second = new DocumentIr("1.1", meta, [], [], []);
        SheetPageMap[] maps = [new SheetPageMap(0, "Sheet1", true, 2)];

        first.ShouldNotBe(second);
        new LayoutResult(first, maps).ShouldNotBe(new LayoutResult(second, maps));
        new LayoutResult(first, maps).ShouldBe(new LayoutResult(first, maps));
    }

    [Fact]
    public void A_with_expression_off_the_shared_defaults_leaves_the_shared_instance_alone()
    {
        // HeaderFooterSpec.Defaults is one instance handed to every sheet whose headerFooter element
        // is absent, and its own remarks send callers to a `with` expression when a sheet states
        // some of the ten facts and not others. That advice is only safe because `with` copies —
        // if any member ever became settable, the same advice would poison every later sheet in the
        // workbook through a static, and the failure would appear in whichever sheet happened to be
        // laid out afterwards rather than in the one that caused it.
        HeaderFooterSpec defaults = HeaderFooterSpec.Defaults;

        HeaderFooterSpec sheet = defaults with { OddHeader = "&LQ3 report", DifferentFirst = true };

        sheet.OddHeader.ShouldBe("&LQ3 report");
        sheet.DifferentFirst.ShouldBeTrue();
        sheet.ScaleWithDoc.ShouldBeTrue();
        sheet.AlignWithMargins.ShouldBeTrue();

        HeaderFooterSpec.Defaults.ShouldBeSameAs(defaults);
        HeaderFooterSpec.Defaults.OddHeader.ShouldBeEmpty();
        HeaderFooterSpec.Defaults.DifferentFirst.ShouldBeFalse();
        HeaderFooterSpec.Defaults.ShouldBe(new HeaderFooterSpec(
            "", "", "", "", "", "", false, false, true, true));
    }

    /// <summary>
    /// A second culture, differing from <see cref="CultureSpec.EnUs"/> in its tag alone. Built with
    /// <c>with</c> rather than from scratch because <see cref="CultureSpec"/> compares its array
    /// members by reference: sharing them is what makes the two instances differ in exactly the one
    /// member this test is about.
    /// </summary>
    private static CultureSpec EnGb { get; } = CultureSpec.EnUs with { Bcp47 = "en-GB" };

    /// <summary>
    /// A <see cref="ResolvedPageSetup"/> that differs only in its two fit targets — everything else
    /// is A4 portrait at 100%, so the comparisons above are about the pair and nothing else.
    /// </summary>
    private static ResolvedPageSetup FitTargets(int? width, int? height) => new(
        PaperWPt: 595.28,
        PaperHPt: 841.89,
        Landscape: false,
        ScalePercent: 100,
        FitToWidth: width,
        FitToHeight: height,
        Margins: new MarginsPt(50.4, 50.5, 54.0, 54.5, 21.6, 21.7),
        HCenter: false,
        VCenter: false,
        Order: PageOrder.DownThenOver,
        PrintGridlines: false,
        PrintHeadings: false,
        Errors: ErrorDisplay.Displayed,
        FirstPageNumber: 1,
        UseFirstPageNumber: false,
        Hf: HeaderFooterSpec.Defaults);

    /// <summary>
    /// Whether the compiler generated value equality for this type — which is what the sweeps
    /// perturb, and what "record" means to them. A record class carries the <c>&lt;Clone&gt;$</c>
    /// copy method a <c>with</c> expression compiles to, whose name no hand-written member can take
    /// because it is not a C# identifier; a record struct has no clone method but carries the same
    /// generated <c>PrintMembers</c>. Over-matching is harmless — the type is then simply required
    /// to bring a canonical vector — and under-matching cannot pass unnoticed, because the table
    /// this feeds is compared against, and is not empty.
    /// </summary>
    private static bool IsRecord(Type type) =>
        type.GetMethod(
            "<Clone>$",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null
        || type.GetMethod(
            "PrintMembers",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;

    // The shapes IsRecord is asserted against. They are declared here rather than reached for in
    // the product assembly because that assembly holds only one of them: every exported record in
    // Rendlio.Layout is a sealed record class, so nothing there separates the two arms. Private
    // and nested, so they stay invisible to the reflection censuses above — those read
    // typeof(ILayoutEngine).Assembly, never this one.
    // Unsealed, and given a subtype so it stays that way: an unsealed record's PrintMembers is
    // `protected virtual` where a sealed one's is `private`, and the predicate has to find both.
    private record RecordClass(int First, string Second);

    private sealed record DerivedRecordClass(int First, string Second, bool Third)
        : RecordClass(First, Second);

    private sealed record SealedRecordClass(int First, string Second);

    private sealed record RecordClassPrintingItself(int First)
    {
        public override string ToString() => $"printed-by-hand:{First}";
    }

    private record struct RecordStruct(int First, string Second);

    private readonly record struct ReadOnlyRecordStruct(int First, string Second);

    private sealed class NotARecordClass
    {
        public int First { get; init; }
    }

    private struct NotARecordStruct
    {
        public int First { get; init; }
    }

    /// <summary>
    /// A minimal <see cref="CfRule"/> as FS-01's reader produces one: <c>containsBlanks</c> is the
    /// rule type that needs no operand, no text and no visual child, so the vector says nothing
    /// beyond the shape. The priority is a parameter so two rules in the same vector differ.
    /// </summary>
    private static CfRule Rule(int priority) => new(
        Priority: priority,
        Type: CfRuleType.ContainsBlanks,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [new CellRange(new CellRef(1, 1), new CellRef(4, 2))],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    /// <summary>A <c>dataBar</c> spec at FS-04 §1's classic defaults, with an opaque fill.</summary>
    private static DataBarSpec Bar() => new(
        Min: new Cfvo(CfvoType.Min, null, false, null),
        Max: new Cfvo(CfvoType.Max, null, false, null),
        Fill: new Rgba(0x63_8E_C6_FFu),
        MinLength: 10,
        MaxLength: 90,
        ShowValue: true,
        Gradient: true,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        Direction: DataBarDirection.Context,
        AxisPosition: DataBarAxisPosition.Automatic,
        NegativeSameAsPositive: false,
        NegativeBorderSameAsPositive: true);

    /// <summary>An <c>iconSet</c> spec at §1's defaults, with the three cfvos a three-icon set carries.</summary>
    private static IconSetSpec Icons() => new(
        SetName: "3TrafficLights1",
        Cfvos:
        [
            new Cfvo(CfvoType.Percent, 0.0, true, null),
            new Cfvo(CfvoType.Percent, 33.0, true, null),
            new Cfvo(CfvoType.Percent, 67.0, true, null),
        ],
        ShowValue: true,
        Reverse: false);

    private static object Construct(Type type, object?[] arguments) =>
        type.GetConstructors().Single().Invoke(arguments);

    /// <summary>
    /// A value of the same type that is not the one given, so that perturbing one member of a record
    /// provably changes it.
    /// </summary>
    private static object Perturb(Type type, object? value) => value switch
    {
        int number => number + 1,
        double number => number + 1.0,
        bool flag => !flag,
        string text => text + "-perturbed",
        DateOnly date => date.AddDays(1),
        MarginsPt margins => margins with { Left = margins.Left + 1.0 },
        HeaderFooterSpec header => header with { OddHeader = header.OddHeader + "-perturbed" },
        ColMetric[] => new ColMetric[] { new(99, 1.0, true) },
        RowMetric[] => new RowMetric[] { new(99, 1.0, true, true) },

        // §13.1's two carried records. The grid moves in its MDW rather than in one of its two
        // lists, because SheetGrid's own remarks make those compare by REFERENCE like every
        // collection member of a C# record — a perturbation that replaced a list with an equal one
        // would "work" for the wrong reason, and one that replaced it with a different one could
        // not tell the two apart. MdwPx is a value member and takes part in equality on its own
        // terms. The slice moves in R1: every member of it is an int, so any of them would do, and
        // the first body row is the one a consumer keys a page off.
        SheetGrid grid => grid with { MdwPx = grid.MdwPx + 1 },
        PageSlice slice => slice with { R1 = slice.R1 + 1 },

        // §14's layer-7 seam. The sheet and the frame each move in a member the OTHER one also has
        // — a name — so neither perturbation could be satisfied by the wrong member of the request;
        // the rectangle moves in X, which is the coordinate a page transform translates and so the
        // one a member dropped from equality would show up in first.
        Sheet sheet => sheet with { Name = sheet.Name + "-perturbed" },
        DrawingFrame frame => frame with { Name = frame.Name + "-perturbed" },
        IrRect rect => rect with { X = rect.X + 1.0 },
        ReportLocation location =>
            new ReportLocation(location.Sheet + "-perturbed", location.Ref, location.ObjectId),
        CfRule rule => rule with { Priority = rule.Priority + 1 },
        DataBarSpec bar => bar with { MinLength = bar.MinLength + 1 },
        IconSetSpec icons => icons with { SetName = icons.SetName + "-perturbed" },
        DxfRecord dxf => dxf with { Font = DxfFont.None },
        CfDataBarPlan plan => plan with { Value = plan.Value + 1.0 },
        CfIconPlan plan => plan with { Value = plan.Value + 1.0 },
        CfRule[] => new CfRule[] { Rule(99) },
        CfFacetClaim[] => new CfFacetClaim[] { new(CfFacet.NumberFormat, Rule(99), DxfRecord.None) },

        // §7's pair. The address moves in its ROW, so the perturbation is not the one a transposed
        // CellRef would also produce; the facets differ in a member CfResolvedFacets.None does not
        // state, so the perturbed value is a legal record and not the empty singleton.
        CellRef cell => new CellRef(cell.Row1 + 1, cell.Col1),
        CfResolvedFacets facets => facets with { SuppressTextOps = !facets.SuppressTextOps },

        // A boxed Rgba reaches here for a nullable Rgba? member too, which is what both of
        // CfCellFormat's colours are — flipping one channel is enough and keeps the value opaque.
        Rgba colour => Rgba.FromRgb((byte)(colour.R ^ 0xFF), colour.G, colour.B),
        BorderEdge edge => edge with
        {
            Style = edge.Style == BorderStyle.Double ? BorderStyle.Hair : BorderStyle.Double,
        },
        _ when type.IsEnum => Enum.GetValues(type).Cast<object>().First(candidate => !candidate.Equals(value)),
        _ => throw new InvalidOperationException(
            $"No perturbation for '{type.Name}'. Add one rather than dropping the member from the "
            + "sweep — an unperturbed member is a member whose equality is unasserted."),
    };

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers()
            .Any(static modifier => modifier == typeof(IsExternalInit));

    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
