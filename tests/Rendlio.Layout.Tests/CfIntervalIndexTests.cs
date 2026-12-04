using System.Diagnostics;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §7's <c>index = IntervalIndex(rules)</c>: that it answers exactly what §3 step 3's
/// containment scan answers, in priority order, and that a whole-column <c>@sqref</c> costs it
/// nothing.
/// </summary>
/// <remarks>
/// <para><b>The scan is the oracle.</b> The index replaces a loop that asked
/// <see cref="CfRanges.Contains(IReadOnlyList{CellRange}, CellRef)"/> of every rule, and that loop is
/// the definition of step 3 — so most of what follows is a differential test against it over the
/// range shapes a <c>@sqref</c> can take. An index that is merely self-consistent would pass a test
/// written from its own behaviour; one compared against the scan cannot.</para>
/// <para><b>Nothing here forces a statistics slot.</b> Every compiled rule below carries a
/// <see cref="Lazy{T}"/> that throws, so a candidate query that reached §4's walk fails loudly rather
/// than merely slowly. That is the "never materialise their cells" requirement in the one form a test
/// can state it: the index is handed a range of 1 048 576 cells and may not read one.</para>
/// </remarks>
public sealed class CfIntervalIndexTests
{
    /// <summary>
    /// A spread of <c>@sqref</c> shapes: a single cell, rectangles that touch and that nest, the two
    /// whole-band forms FS-01 §4.6 expands, a rule stating two disjoint ranges, one stating two
    /// overlapping ranges, and a range whose corners arrive the wrong way round.
    /// </summary>
    private static readonly (string What, CellRange[] Ranges)[] Shapes =
    [
        ("one cell", [Range("C3", "C3")]),
        ("a rectangle", [Range("B2", "D6")]),
        ("a rectangle sharing an edge with it", [Range("D6", "F9")]),
        ("a rectangle nested inside it", [Range("C3", "C4")]),
        ("a whole column", [Range("C1", "C1048576")]),
        ("a three-column band", [Range("B1", "D1048576")]),
        ("a whole row", [Range("A5", "XFD5")]),
        ("the whole grid", [Range("A1", "XFD1048576")]),
        ("two disjoint ranges", [Range("A1", "A2"), Range("F10", "G12")]),
        ("two overlapping ranges", [Range("B2", "D4"), Range("C3", "E5")]),
        ("corners the wrong way round", [new CellRange(A1.Parse("E8"), A1.Parse("B3"))]),
        ("no range at all", []),
    ];

    /// <summary>
    /// The addresses every shape is asked about: the corners and the just-outsides of the shapes
    /// above, the far corner of the grid, and a cell no shape reaches.
    /// </summary>
    private static readonly string[] Probes =
    [
        "A1", "A2", "A3", "B1", "B2", "B3", "C1", "C2", "C3", "C4", "C5", "D4", "D6", "D7",
        "E5", "E8", "F9", "F10", "G12", "H1", "H20", "XFD5", "XFD1048576", "C1048576", "Z900",
    ];

    [Fact]
    public void The_index_answers_exactly_what_step_3s_containment_scan_answers()
    {
        // The whole contract, over every shape against every probe: same rules, same order, no
        // duplicates. Built once over all twelve shapes so the shapes interleave — an index whose
        // tree put a rule in the wrong subtree would still answer correctly if it held one interval.
        IReadOnlyList<CfCompiledRule> rules = Compile(Shapes.Select(static shape => shape.Ranges));
        var index = CfIntervalIndex.Build(rules);

        foreach (string probe in Probes)
        {
            CellRef cell = A1.Parse(probe);

            // The scan: every rule whose union contains the cell, in the order the list holds them,
            // which is §3 step 2's priority order.
            int[] scanned =
            [
                .. Enumerable.Range(0, rules.Count)
                    .Where(at => CfRanges.Contains(rules[at].Rule.Ranges, cell)),
            ];

            Candidates(index, cell).ShouldBe(scanned, customMessage: probe);
        }
    }

    [Fact]
    public void One_rules_two_overlapping_ranges_list_it_once()
    {
        // The one thing the scan got for free and an interval index has to arrange: it holds a span
        // per RANGE, so a rule whose ranges overlap is reached twice for a cell in the overlap. Two
        // entries would claim its facets twice, take §3 step 5's one-bar slot twice, and put the rule
        // in `Matched` twice.
        IReadOnlyList<CfCompiledRule> rules = Compile([[Range("B2", "D4"), Range("C3", "E5")]]);
        var index = CfIntervalIndex.Build(rules);

        // C3 is in both ranges; B2 and E5 are in one each.
        Candidates(index, A1.Parse("C3")).ShouldBe([0]);
        Candidates(index, A1.Parse("B2")).ShouldBe([0]);
        Candidates(index, A1.Parse("E5")).ShouldBe([0]);
        Candidates(index, A1.Parse("A1")).ShouldBeEmpty();
    }

    [Fact]
    public void Candidates_come_back_ascending_which_is_section_3_step_2s_priority_order()
    {
        // The list the index is built from is already priority-sorted, so an index that answered in
        // any other order would invert §6 step 2's first-claim-wins and §3 step 5's one-per-kind. The
        // ranges below are declared so that the tree cannot hand them back in list order by accident:
        // rule 0's row span is the widest and rule 3's the narrowest, which is the reverse of the
        // order a walk down the tree's middle sets reaches them in.
        var index = CfIntervalIndex.Build(Compile(
        [
            [Range("A1", "Z1048576")],
            [Range("A100", "Z900")],
            [Range("A400", "Z600")],
            [Range("A500", "Z500")],
        ]));

        Candidates(index, A1.Parse("A500")).ShouldBe([0, 1, 2, 3]);
        Candidates(index, A1.Parse("A450")).ShouldBe([0, 1, 2]);
        Candidates(index, A1.Parse("A200")).ShouldBe([0, 1]);
        Candidates(index, A1.Parse("A1")).ShouldBe([0]);
    }

    [Fact]
    public void A_whole_column_sqref_is_answered_without_reading_a_cell_of_it()
    {
        // FS-04 §7: "whole-column/whole-row sqrefs must stay cheap — never materialise their cells".
        // The rule below covers 1 048 576 cells, and the two extremes of it answer the same way as
        // its middle — in the time a handful of integer compares takes rather than a walk. The
        // statistics slot throwing is the sharp end: an implementation that reached §4's domain to
        // decide containment fails here rather than taking a minute.
        var index = CfIntervalIndex.Build(Compile([[Range("C1", "C1048576")]]));

        foreach (string probe in (string[])["C1", "C2", "C524288", "C1048575", "C1048576"])
        {
            Candidates(index, A1.Parse(probe)).ShouldBe([0], customMessage: probe);
        }

        foreach (string probe in (string[])["B1", "D1", "B1048576", "D1048576"])
        {
            Candidates(index, A1.Parse(probe)).ShouldBeEmpty(probe);
        }
    }

    [Fact]
    public void A_thousand_nested_whole_column_ranges_answer_in_bounded_time()
    {
        // The shape that kills the simpler structure. A band table over the distinct row boundaries
        // gives n bands each listing n rules — a thousand nested ranges is a million entries, and
        // §8's cap admits sixty-five times that many rules. The centred tree is O(n) in memory and
        // log n deep because its centre is the median ENDPOINT, so this builds and answers rather
        // than allocating quadratically.
        //
        // The assertion is the answer, not the clock: a duration is a flake on a loaded box. What
        // makes it a bound is that the innermost cell reaches all thousand rules and the outermost
        // reaches one, which is only true of a structure that walked the nesting rather than the
        // sheet.
        const int Nested = 1_000;
        var index = CfIntervalIndex.Build(Compile(
        [
            .. Enumerable.Range(0, Nested)
                .Select(static depth => (CellRange[])
                [
                    new CellRange(
                        new CellRef(depth + 1, 1),
                        new CellRef(CellRef.MaxRow - depth, 1)),
                ]),
        ]));

        Candidates(index, new CellRef(CellRef.MaxRow / 2, 1)).Length.ShouldBe(Nested);
        Candidates(index, new CellRef(1, 1)).ShouldBe([0]);
        Candidates(index, new CellRef(CellRef.MaxRow, 1)).ShouldBe([0]);
        Candidates(index, new CellRef(Nested, 1)).Length.ShouldBe(Nested);
        Candidates(index, new CellRef(Nested - 1, 1)).Length.ShouldBe(Nested - 1);
    }

    [Fact]
    public void A_rule_stating_no_range_contains_no_cell_and_the_empty_sheet_answers_nothing()
    {
        // Both degenerate inputs, because they are reachable: FS-01 §4.2 refuses a @sqref token by
        // token, so a rule whose every token was refused states no range at all — and a sheet may
        // state no conditionalFormatting block.
        CfIntervalIndex.Build(Compile([[]])).ShouldSatisfyAllConditions(
            index => Candidates(index, A1.Parse("A1")).ShouldBeEmpty(),
            index => Candidates(index, A1.Parse("XFD1048576")).ShouldBeEmpty());

        CfIntervalIndex.Build([]).ShouldBeSameAs(CfIntervalIndex.Empty);
        Candidates(CfIntervalIndex.Empty, A1.Parse("A1")).ShouldBeEmpty();
    }

    [Fact]
    public void Two_builds_over_the_same_rules_answer_identically()
    {
        // FS-00 §3 R4. The build sorts with Array.Sort, which is an unstable introsort — so the
        // comparators have to be total orders or two spans sharing a row key could land either way
        // round and the tree would depend on the sort's pivot choices. Every shape below shares a row
        // span with another on purpose, which is the input that makes the tie-break load-bearing.
        CellRange[][] ranges =
        [
            [Range("B2", "D6")],
            [Range("B2", "D6")],
            [Range("B2", "F6")],
            [Range("A2", "D6")],
            [Range("B2", "D6"), Range("B2", "D6")],
        ];

        var first = CfIntervalIndex.Build(Compile(ranges));
        var second = CfIntervalIndex.Build(Compile(ranges));

        foreach (string probe in Probes)
        {
            CellRef cell = A1.Parse(probe);
            Candidates(first, cell).ShouldBe(Candidates(second, cell), customMessage: probe);
        }
    }

    [Fact]
    public void The_evaluator_reaches_the_same_candidates_through_the_index_as_the_scan_did()
    {
        // The seam, over a workbook the real FS-01 front parsed: CfEvaluator.Candidates is the
        // published spelling of step 3 and now answers through the index, so it is checked against
        // the same oracle — every rule of the sheet whose union contains the cell, in list order.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        foreach (string probe in (string[])["A1", "B1", "B2", "B3", "C2", "D4", "E1", "Z99"])
        {
            CellRef cell = A1.Parse(probe);

            run.Evaluator.Candidates(cell).ShouldBe(
                run.Rules.Where(rule => CfRanges.Contains(rule.Ranges, cell)),
                customMessage: probe);
        }
    }

    /// <summary>
    /// The index's answer as an array, so an assertion can compare it to the scan's — and so the
    /// buffer the index appends to is copied out rather than handed on, which is the ownership the
    /// <c>ref</c> parameter states.
    /// </summary>
    private static int[] Candidates(CfIntervalIndex index, CellRef cell)
    {
        List<int>? into = null;
        index.Candidates(cell, ref into);
        return into is null ? [] : [.. into];
    }

    private static CellRange Range(string from, string to) => new(A1.Parse(from), A1.Parse(to));

    /// <summary>
    /// One compiled rule per range union, in the order given — which the index reads as priority
    /// order.
    /// </summary>
    /// <remarks>
    /// The statistics slot throws rather than computing: the index decides containment from the
    /// ranges alone, so forcing it is a defect and not a slow path. Everything else is the shape
    /// <see cref="CfRuleCollection"/> produces for a rule with no dxf and no visual child.
    /// </remarks>
    private static IReadOnlyList<CfCompiledRule> Compile(IEnumerable<CellRange[]> unions) =>
    [
        .. unions.Select(static (ranges, at) => new CfCompiledRule(
            Rule(at + 1, ranges),
            Dxf: null,
            Duplicates: null,
            Refused: false,
            new Lazy<CfRangeStatistics>(static () => throw new UnreachableException(
                "FS-04 §7's interval index decides containment from a rule's ranges; forcing §4's "
                + "statistics slot would walk the cells the index exists to avoid materialising.")),
            Scale: null,
            new CfPreparedRule())),
    ];

    private static CfRule Rule(int priority, IReadOnlyList<CellRange> ranges) => new(
        Priority: priority,
        Type: CfRuleType.ContainsBlanks,
        StopIfTrue: false,
        DxfId: null,
        Ranges: ranges,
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
}
