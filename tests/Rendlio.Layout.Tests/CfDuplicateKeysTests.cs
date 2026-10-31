using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfDuplicateKeys"/> — FS-04 §5.4's key at the unit, where the fixture cannot reach: the
/// prefixes that keep the three value classes apart, and the <c>G15</c> boundary itself.
/// </summary>
public sealed class CfDuplicateKeysTests
{
    [Fact]
    public void The_key_of_each_class_is_the_one_FS_04_5_4_spells()
    {
        // §5.4: Text → "T:" + caseFold(s); Number → "N:" + v.ToString("G15", invariant);
        // Boolean → "B:TRUE"/"B:FALSE". The prefixes are what make "Number never equals Text"
        // (Open 4) a property of the key rather than of a lookup.
        CfDuplicateKeys.KeyOf(Text("alpha")).ShouldBe("T:alpha");
        CfDuplicateKeys.KeyOf(new CellValue.Number(1)).ShouldBe("N:1");
        CfDuplicateKeys.KeyOf(new CellValue.Boolean(true)).ShouldBe("B:TRUE");
        CfDuplicateKeys.KeyOf(new CellValue.Boolean(false)).ShouldBe("B:FALSE");
    }

    [Fact]
    public void Blank_and_error_cells_have_no_key_at_all()
    {
        // §5.4: "never counted and never match" — one null covers both halves, because a value with
        // no key is neither counted into the map nor looked up in it.
        CfDuplicateKeys.KeyOf(CellValue.Blank.Instance).ShouldBeNull();
        CfDuplicateKeys.KeyOf(new CellValue.Error(CellError.NA)).ShouldBeNull();
        CfDuplicateKeys.KeyOf(new CellValue.Error(CellError.Unknown, "#WHAT!")).ShouldBeNull();
    }

    [Fact]
    public void The_text_key_is_not_folded_and_the_grouping_is()
    {
        // §5.4: "the text key is a sketch of 'group case-insensitively', not an instruction to
        // materialise a folded string — group through the shared comparer instead". So the key
        // keeps the cell's own characters, and it is the map that folds. Materialising it with
        // ToUpperInvariant would make duplicate detection depend on how the host runtime was built
        // (FS-04 OPEN-12), which is the one thing FS-00 §3 R4 forbids.
        CfDuplicateKeys.KeyOf(Text("ALPHA")).ShouldBe("T:ALPHA");
        CfTextFold.Comparer.Equals(
                CfDuplicateKeys.KeyOf(Text("alpha")),
                CfDuplicateKeys.KeyOf(Text("ALPHA")))
            .ShouldBeTrue();
    }

    [Fact]
    public void A_rich_text_cell_keys_on_its_runs_concatenated()
    {
        // FS-01 §5 makes a text cell a list of runs; a key taken from the first run would put
        // `half a loaf` and `half the loaf` in one group.
        CfDuplicateKeys
            .KeyOf(new CellValue.Text(new RichText([new RichRun("half ", null), new RichRun("a loaf", null)])))
            .ShouldBe("T:half a loaf");
    }

    [Theory]

    // §5.4's own worked case: 0.1 + 0.2 is not 0.3 and keys as though it were.
    [InlineData(0.30000000000000004, "N:0.3")]
    [InlineData(0.3, "N:0.3")]

    // The boundary itself: G15 keeps fifteen significant digits, so a sixteenth-digit difference
    // collapses and a fifteenth-digit one does not.
    [InlineData(1.00000000000000, "N:1")]
    [InlineData(1.000000000000001, "N:1")]
    [InlineData(1.00000000000001, "N:1.00000000000001")]
    [InlineData(-0.5, "N:-0.5")]
    [InlineData(1e+300, "N:1E+300")]
    public void The_number_key_is_G15_in_the_invariant_culture(double value, string key) =>
        CfDuplicateKeys.KeyOf(new CellValue.Number(value)).ShouldBe(key);

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_number_key_never_reads_the_current_culture(string culture)
    {
        // §5.4 pins the conversion to the invariant culture, and this is the call site where a
        // miss would hide longest: a key taken under a decimal comma still groups 0.1+0.2 with 0.3,
        // so every assertion about duplicate detection would keep passing while the key itself had
        // become a fact about the host. FS-00 §3 R4 is about the key as much as about the verdict.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The control: taken the obvious way, G15 really does move under this host.
            (0.1 + 0.2).ToString("G15", CultureInfo.CurrentCulture).ShouldBe("0,3");

            CfDuplicateKeys.KeyOf(new CellValue.Number(0.1 + 0.2)).ShouldBe("N:0.3");
            CfDuplicateKeys.KeyOf(new CellValue.Number(-1234.5)).ShouldBe("N:-1234.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_cell_the_union_covers_twice_is_counted_once()
    {
        // §5.4's scope is the rule's range UNION, and `@sqref` is a space-separated list that may
        // overlap — `"A1:A8 A1:A4"` is a shape a producer can write and Excel does not normalise.
        // Counting per range instead of per cell doubles every cell of the overlap, which turns
        // `uniqueValues` OFF for a cell that is genuinely alone and `duplicateValues` ON for it:
        // the opposite answer on both types, from a file that is not malformed. No fixture cell can
        // show this — the committed workbook's two ranges are disjoint — so it is pinned here.
        Sheet sheet = CfRun.Of(CfFixtureNames.DupUnique).Sheet;
        var disjoint = new CfDuplicateKeys(sheet, [Range("A1", "A8")]);
        var overlapping = new CfDuplicateKeys(
            sheet,
            [Range("A1", "A8"), Range("A1", "A4"), Range("A2", "A3")]);

        // A1 holds `alpha` and lies in two of the three ranges; A2 holds the number 1 and lies in
        // all three. A per-range count would answer 2 and 3.
        disjoint.CountOf(Text("alpha")).ShouldBe(1);
        overlapping.CountOf(Text("alpha")).ShouldBe(1);

        disjoint.CountOf(new CellValue.Number(1)).ShouldBe(1);
        overlapping.CountOf(new CellValue.Number(1)).ShouldBe(1);
    }

    [Fact]
    public void A_hidden_row_is_counted_exactly_as_a_visible_one()
    {
        // §5.4's scope sentence ends "hidden cells included", and §3 says the same of what a hidden
        // row carries. The scan consults `Row.Hidden` nowhere, and that IS the rule — pinned here
        // because skipping hidden rows reads as an obvious optimisation of a whole-sheet walk, and
        // taking it would change which cells a rule highlights on any workbook that has one: a
        // value whose only partner sits on a hidden row stops being a duplicate and comes back
        // unique, the opposite answer on both of §5.4's types, from a file that is not malformed.
        // No committed workbook can show it — the fixture states no hidden row, which is asserted
        // so that the sheet built below is a real change from the one beside it.
        Sheet visible = CfRun.Of(CfFixtureNames.DupUnique).Sheet;
        visible.Rows.ShouldAllBe(row => !row.Hidden);

        Sheet hidden = visible with
        {
            Rows = [.. visible.Rows.Select(static row => row with { Hidden = true })],
        };

        hidden.Rows.ShouldAllBe(row => row.Hidden);
        hidden.Rows.Count.ShouldBe(visible.Rows.Count);

        // The union the fixture's own duplicateValues rule states.
        CellRange[] union = [Range("A1", "A8"), Range("C1", "C4")];
        var shown = new CfDuplicateKeys(visible, union);
        var concealed = new CfDuplicateKeys(hidden, union);

        // The anchor: `alpha` at A1 pairs with `ALPHA` at C1 across the union, so the comparison
        // below runs over a scope that holds a duplicate rather than over two columns of zeroes.
        shown.CountOf(Text("alpha")).ShouldBe(2);

        foreach (Cell cell in visible.Rows.SelectMany(static row => row.Cells))
        {
            concealed.CountOf(cell.Value)
                .ShouldBe(shown.CountOf(cell.Value), customMessage: cell.Ref.ToString());
        }
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => CfDuplicateKeys.KeyOf(null!));
        Should.Throw<ArgumentNullException>(static () => new CfDuplicateKeys(null!, []));
        Should.Throw<ArgumentNullException>(static () =>
            new CfDuplicateKeys(CfRun.Of(CfFixtureNames.DupUnique).Sheet, null!));
        Should.Throw<ArgumentNullException>(static () =>
            new CfDuplicateKeys(CfRun.Of(CfFixtureNames.DupUnique).Sheet, []).CountOf(null!));
    }

    private static CellRange Range(string from, string to) => new(A1.Parse(from), A1.Parse(to));

    private static CellValue.Text Text(string text) => new(RichText.Plain(text));
}
