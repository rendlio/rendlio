using System.Reflection;
using System.Runtime.CompilerServices;
using Rendlio.Ir;
using Rendlio.NumberFormats;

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
    /// Every type §13 declares as a record, with a canonical argument vector. The vectors are written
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
        string[] excluded = [nameof(LayoutResult), nameof(RenderOptions)];

        string[] published =
        [
            .. typeof(ILayoutEngine).Assembly.GetExportedTypes()
                .Where(static type => !type.IsInterface && !type.IsEnum)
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
        List<string> offenders = [];
        foreach (Type type in typeof(ILayoutEngine).Assembly.GetExportedTypes())
        {
            if (type.IsInterface || type.IsEnum)
            {
                continue;
            }

            type.IsSealed.ShouldBeTrue(type.Name);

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
    public void RenderOptions_round_trips_its_four_values_and_compares_by_value()
    {
        var options = new RenderOptions(
            deterministic: true,
            referenceDateTime: new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            culture: CultureSpec.EnUs,
            inputFileName: "invoice.xlsx");

        options.Deterministic.ShouldBeTrue();
        options.ReferenceDateTime.ShouldBe(new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc));
        options.Culture.ShouldBeSameAs(CultureSpec.EnUs);
        options.InputFileName.ShouldBe("invoice.xlsx");

        options.ShouldBe(new RenderOptions(
            true,
            new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "invoice.xlsx"));
        options.ShouldNotBe(new RenderOptions(
            false,
            new DateTime(2026, 8, 28, 13, 45, 0, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "invoice.xlsx"));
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
    public void RenderOptions_refuses_a_null_culture_or_file_name()
    {
        // These two arrive from outside this assembly — the orchestrator maps FS-10's flags onto
        // them — so the nullable annotation is advice at that call site and not a guarantee here.
        Should.Throw<ArgumentNullException>(() =>
                new RenderOptions(false, default, null!, "in.xlsx"))
            .ParamName.ShouldBe("culture");

        Should.Throw<ArgumentNullException>(() =>
                new RenderOptions(false, default, CultureSpec.EnUs, null!))
            .ParamName.ShouldBe("inputFileName");
    }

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
        MarginsPt margins => margins with { Left = margins.Left + 1.0 },
        HeaderFooterSpec header => header with { OddHeader = header.OddHeader + "-perturbed" },
        ColMetric[] => new ColMetric[] { new(99, 1.0, true) },
        RowMetric[] => new RowMetric[] { new(99, 1.0, true, true) },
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
