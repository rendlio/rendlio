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

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => CfDuplicateKeys.KeyOf(null!));
        Should.Throw<ArgumentNullException>(static () => new CfDuplicateKeys(null!, []));
        Should.Throw<ArgumentNullException>(static () =>
            new CfDuplicateKeys(CfRun.Of(CfFixtureNames.DupUnique).Sheet, null!));
    }

    private static CellValue.Text Text(string text) => new(RichText.Plain(text));
}
