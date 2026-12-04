using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// Every cached value kind FS-11 §5.2's snapshot carries, written by
/// <see cref="NativeRecalcEngine.LoadWorkbook"/> and read back out of the engine that received it —
/// a write→read→compare over the wire rather than a reading of either codec.
/// </summary>
/// <remarks>
/// <para><b>Why a round trip and not an assertion about the bytes.</b> The two halves of this format
/// are hand-written in two languages (ADR-019 decision 5), and what keeps them one format is that
/// each constant carries the other side's value — a claim that is true by inspection right up until
/// one side changes. A kind byte written as 3 and read as 2, or an offset plane counted in
/// characters where the pool is bytes, is invisible to both codecs and to every test that drives
/// only the outbound half: the engine simply answers about a different cell, and FS-04 §5.1 paints
/// on it.</para>
/// <para><b>The expression is <c>A1</c> and the origin is <c>A1</c></b>, so FS-11 §4 rule 2's Δ makes
/// each requested cell read <em>itself</em>. One prepare therefore measures as many cells as the
/// request carries, and the answer for cell <em>n</em> is the snapshot's own value for cell
/// <em>n</em> — which is what makes a transposition or an off-by-one in any plane a disagreement
/// rather than a coincidence.</para>
/// </remarks>
public sealed class WireRoundTripTests
{
    /// <summary>
    /// The rule text that reads the cell it is evaluated at: relative in both axes, anchored at the
    /// origin every test below prepares from.
    /// </summary>
    private const string ReadsItsOwnCell = "A1";

    /// <summary>The origin every prepare uses, and the top of the column the cells are written to.</summary>
    private static CellRef Origin => new(1, 1);

    [Fact]
    public void Every_error_the_wire_carries_comes_back_as_the_error_the_snapshot_sent()
    {
        // FS-11 §5.2's wire format carries nine of FS-01 §4.3's fourteen, and the two tables that
        // map them — NativeRecalcEngine.ErrorCode outbound, ErrorKind inbound — are each other's
        // inverse with a gap at 7 (#GETTING_DATA). Inverses are exactly what a round trip measures
        // and what reading cannot: two tables shifted by one agree with each other perfectly and
        // turn every cached #N/A into a #REF!, which FS-04 §5.1 then compares against.
        CellError[] carried =
        [
            CellError.Null,
            CellError.Div0,
            CellError.Value,
            CellError.Ref,
            CellError.Name,
            CellError.Num,
            CellError.NA,
            CellError.Spill,
            CellError.Calc,
        ];

        List<(int Row, int Column, CellValue Value)> cells = [];
        for (int at = 0; at < carried.Length; at++)
        {
            cells.Add((at + 1, 1, new CellValue.Error(carried[at])));
        }

        IReadOnlyList<EngineValue> answered = Read(
            NativeShim.Workbook(
                DateSystem.Date1900,
                [NativeShim.Worksheet(0, 1, "Errors", cells)],
                []),
            [.. Enumerable.Range(1, carried.Length).Select(static row => new CellRef(row, 1))]);

        List<string> disagreements = [];
        for (int at = 0; at < carried.Length; at++)
        {
            EngineValue value = answered[at];
            if (value.Kind != EngineValueKind.Error || value.Error != carried[at])
            {
                disagreements.Add(
                    "A" + (at + 1).ToString(CultureInfo.InvariantCulture) + " held " + carried[at]
                    + " and read back as " + value.Kind + "/" + value.Error);
            }
        }

        string.Join("; ", disagreements).ShouldBeEmpty(
            "an error that does not survive the round trip is a cached literal the engine compares "
            + "against as some OTHER literal, with nothing reported anywhere");
    }

    [Fact]
    public void A_text_cell_crosses_by_bytes_and_the_cell_after_it_is_still_whole()
    {
        // The string plane is a byte pool with a u32 offset per cell, and the one arithmetic that
        // has to be in bytes is the offset. A pool indexed in CHARACTERS agrees with itself for
        // ASCII and slices every later cell short the moment one cell is not — which is a silent
        // wrong answer for exactly the workbooks a European or CJK user opens, and is invisible to
        // any test whose strings are ASCII.
        const string Multibyte = "Grüße, 世界 🌍";
        const string After = "the cell after it";

        Multibyte.Length.ShouldNotBe(
            System.Text.Encoding.UTF8.GetByteCount(Multibyte),
            "the control: this string is only a measurement if its byte count and its character "
            + "count differ");

        IReadOnlyList<EngineValue> answered = Read(
            NativeShim.Workbook(
                DateSystem.Date1900,
                [
                    NativeShim.Worksheet(
                        0,
                        1,
                        "Text",
                        [
                            (1, 1, new CellValue.Text(RichText.Plain(Multibyte))),
                            (2, 1, new CellValue.Text(RichText.Plain(After))),
                        ]),
                ],
                []),
            [new CellRef(1, 1), new CellRef(2, 1)]);

        answered[0].Kind.ShouldBe(EngineValueKind.Text);
        answered[0].Text.ShouldBe(Multibyte);
        answered[1].Kind.ShouldBe(EngineValueKind.Text);
        answered[1].Text.ShouldBe(After);
    }

    [Fact]
    public void A_rich_text_cell_crosses_as_the_text_of_all_its_runs()
    {
        // FS-11 §2.7 (a) sends a cached value, and a shared string's runs are a rendering fact the
        // engine has no model for — so the wire carries the concatenation. A codec that sent the
        // first run alone would hand the engine a shorter string, and FS-04 §5.1's `containsText`
        // would answer on the part of the cell the file happens to have styled first.
        RichText runs = new([
            new RichRun("first", null),
            new RichRun(" ", null),
            new RichRun("second", null),
        ]);

        IReadOnlyList<EngineValue> answered = Read(
            NativeShim.Workbook("Runs", DateSystem.Date1900, (1, 1, new CellValue.Text(runs))),
            [Origin]);

        answered.ShouldHaveSingleItem().Text.ShouldBe("first second");
    }

    [Fact]
    public void A_number_crosses_as_its_own_sixty_four_bits()
    {
        // FS-11 OPEN-9's documented fallback: bit-identical. A double that went out through any
        // decimal form would come back a last bit away, and what consumes a formatting-scope number
        // is a comparison — FS-04 §5.1's cmp, a cfvo threshold — where one bit is a cell that takes
        // a different colour.
        double[] numbers =
        [
            0.1 + 0.2,
            double.MaxValue,
            double.Epsilon,
            -1.0 / 3.0,
            NativeShim.ReferenceSerial1900,
        ];

        List<(int Row, int Column, CellValue Value)> cells =
            [.. numbers.Select(static (number, at) =>
                (at + 1, 1, (CellValue)new CellValue.Number(number)))];

        IReadOnlyList<EngineValue> answered = Read(
            NativeShim.Workbook(DateSystem.Date1900, [NativeShim.Worksheet(0, 1, "Numbers", cells)], []),
            [.. Enumerable.Range(1, numbers.Length).Select(static row => new CellRef(row, 1))]);

        long[] sent = [.. numbers.Select(BitConverter.DoubleToInt64Bits)];
        long[] returned = [.. answered.Select(static value => BitConverter.DoubleToInt64Bits(value.Number))];

        returned.ShouldBe(sent);

        // The control: every one of these is a NUMBER on the way back, so the comparison above is a
        // measurement of the number plane rather than of five zeroes read off some other kind.
        answered.ShouldAllBe(static value => value.Kind == EngineValueKind.Number);
    }

    [Fact]
    public void A_boolean_crosses_as_its_own_kind_and_not_as_one_or_zero()
    {
        // TRUE and FALSE are two kind bytes on this wire (KIND_BOOL_TRUE, KIND_BOOL_FALSE) and not
        // a number plane word, so a cached TRUE that arrived as 1 would satisfy FS-04 §5.1's
        // numeric comparisons and fail its `equal` against TRUE.
        IReadOnlyList<EngineValue> answered = Read(
            NativeShim.Workbook(
                DateSystem.Date1900,
                [
                    NativeShim.Worksheet(
                        0,
                        1,
                        "Booleans",
                        [
                            (1, 1, new CellValue.Boolean(true)),
                            (2, 1, new CellValue.Boolean(false)),
                        ]),
                ],
                []),
            [new CellRef(1, 1), new CellRef(2, 1)]);

        answered[0].Kind.ShouldBe(EngineValueKind.Boolean);
        answered[0].Boolean.ShouldBeTrue();
        answered[1].Kind.ShouldBe(EngineValueKind.Boolean);
        answered[1].Boolean.ShouldBeFalse();
    }

    [Fact]
    public void Values_stay_positional_across_more_than_one_abi_call()
    {
        // FS-11 §4 rule 2 makes the results positional and exactly one per requested cell, and this
        // adapter answers a request of any size by splitting it into calls of
        // CellsPerAbiCall (1,024, FormattingEvaluation.BatchSize). Every other test in this lane
        // asks for fewer cells than that, so the accumulation across the split — `at += count`, and
        // one list appended to in request order — is measured here and nowhere else. A batch
        // re-sent, dropped or appended out of order paints the wrong cells with no error anywhere.
        int count = (NativeRecalcEngine.CellsPerAbiCall * 2) + 7;
        count.ShouldBeGreaterThan(
            NativeRecalcEngine.CellsPerAbiCall * 2,
            "the control: the request has to span at least three calls, the last of them partial");

        List<(int Row, int Column, CellValue Value)> cells =
            [.. Enumerable.Range(1, count).Select(static row =>
                (row, 1, (CellValue)new CellValue.Number(row)))];

        IReadOnlyList<EngineValue> answered = Read(
            NativeShim.Workbook(DateSystem.Date1900, [NativeShim.Worksheet(0, 1, "Long", cells)], []),
            [.. Enumerable.Range(1, count).Select(static row => new CellRef(row, 1))]);

        answered.Count.ShouldBe(count);

        // Each cell holds its own row number, so the whole list is its own index — a shuffle, a
        // repeat or a missing batch is a disagreement at the first cell it touches.
        List<string> disagreements = [];
        for (int at = 0; at < count; at++)
        {
            if (answered[at].Kind != EngineValueKind.Number || answered[at].Number != at + 1)
            {
                disagreements.Add(
                    "A" + (at + 1).ToString(CultureInfo.InvariantCulture) + " answered "
                    + answered[at].Kind + "/"
                    + answered[at].Number.ToString(CultureInfo.InvariantCulture));
            }
        }

        string.Join("; ", disagreements.Take(10)).ShouldBeEmpty(
            disagreements.Count.ToString(CultureInfo.InvariantCulture)
            + " of " + count.ToString(CultureInfo.InvariantCulture)
            + " cells came back as some other cell's value");
    }

    [Fact]
    public void An_empty_cell_list_is_answered_without_an_abi_call()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(
            NativeShim.Workbook("Empty", DateSystem.Date1900, (1, 1, new CellValue.Number(1))),
            CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, Origin, ReadsItsOwnCell);

        // A rule whose covered range is empty is a rule with no cells to answer for, and FS-11 §4
        // rule 2's "exactly one per requested cell" is satisfied by none. What it may not be is a
        // request the shim is handed with a zero-length cell plane — the request's cell list is
        // what selects the analysis form from the evaluating one (§5.2, OPEN-15), so an empty
        // batch would re-analyse rather than evaluate, and the analysis form answers with
        // MAGIC_PREPARED where this path reads MAGIC_VALUES. A call that was made would therefore
        // fault here rather than return, which is how this side observes that none was.
        engine.EvaluateExpressions(
            workbook, prepared, [], NativeShim.Options(), CancellationToken.None)
            .ShouldBeEmpty();
    }

    /// <summary>
    /// Loads <paramref name="model"/>, prepares <see cref="ReadsItsOwnCell"/> at
    /// <see cref="Origin"/> and evaluates it over <paramref name="cells"/>.
    /// </summary>
    /// <param name="model">The snapshot to send.</param>
    /// <param name="cells">The cells to read back, in request order.</param>
    /// <returns>One value per requested cell.</returns>
    private static IReadOnlyList<EngineValue> Read(WorkbookModel model, IReadOnlyList<CellRef> cells)
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, Origin, ReadsItsOwnCell);

        prepared.Refusal.ShouldBeNull();

        IReadOnlyList<EngineValue> answered = engine.EvaluateExpressions(
            workbook, prepared, cells, NativeShim.Options(), CancellationToken.None);

        answered.Count.ShouldBe(cells.Count);
        return answered;
    }
}
