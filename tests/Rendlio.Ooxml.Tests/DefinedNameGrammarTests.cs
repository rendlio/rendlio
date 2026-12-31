using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.6's reference grammar, production by production — and, just as importantly, what it
/// refuses: every rejection here is a W1023 the reader raises rather than a rule it invents.
/// </summary>
public sealed class DefinedNameGrammarTests
{
    public static TheoryData<string, string, NameAreaKind, int, int, int, int> Accepted => new()
    {
        // text, sheet, kind, fromRow, fromCol, toRow, toCol
        { "Sheet1!$A$1", "Sheet1", NameAreaKind.Rectangle, 1, 1, 1, 1 },

        // "$ markers are optional in the grammar (files in the wild contain both forms)."
        { "Sheet1!A1", "Sheet1", NameAreaKind.Rectangle, 1, 1, 1, 1 },
        { "Sheet1!$A$1:$B$5", "Sheet1", NameAreaKind.Rectangle, 1, 1, 5, 2 },
        { "Sheet1!A1:$B$5", "Sheet1", NameAreaKind.Rectangle, 1, 1, 5, 2 },

        // A rectangle is its corners, so the reversed spelling names the same one.
        { "Sheet1!$B$5:$A$1", "Sheet1", NameAreaKind.Rectangle, 1, 1, 5, 2 },

        // rowRange spans every column; colRange spans every row.
        { "Sheet1!$1:$3", "Sheet1", NameAreaKind.RowRange, 1, 1, 3, CellRef.MaxColumn },
        { "Sheet1!1:3", "Sheet1", NameAreaKind.RowRange, 1, 1, 3, CellRef.MaxColumn },
        { "Sheet1!$3:$1", "Sheet1", NameAreaKind.RowRange, 1, 1, 3, CellRef.MaxColumn },
        { "Sheet1!$A:$C", "Sheet1", NameAreaKind.ColumnRange, 1, 1, CellRef.MaxRow, 3 },
        { "Sheet1!A:C", "Sheet1", NameAreaKind.ColumnRange, 1, 1, CellRef.MaxRow, 3 },

        // The last addressable cell (§4.2): XFD, 1 048 576.
        {
            "Sheet1!$XFD$1048576",
            "Sheet1",
            NameAreaKind.Rectangle,
            CellRef.MaxRow,
            CellRef.MaxColumn,
            CellRef.MaxRow,
            CellRef.MaxColumn
        },

        // A quoted sheet name loses its quotes, and '' becomes one apostrophe.
        { "'Data Sheet'!$A$1", "Data Sheet", NameAreaKind.Rectangle, 1, 1, 1, 1 },
        { "'It''s Here'!$A$1", "It's Here", NameAreaKind.Rectangle, 1, 1, 1, 1 },

        // A comma inside a quoted name is part of the name, not a ref separator — which is why
        // the union cannot be found by splitting the text first.
        { "'A,B'!$A$1", "A,B", NameAreaKind.Rectangle, 1, 1, 1, 1 },
        { "'!'!$A$1", "!", NameAreaKind.Rectangle, 1, 1, 1, 1 },

        // The hardest case in `"'" (char | "''")* "'"`: an escaped apostrophe immediately before
        // the closing quote, so three quotes run together and only the lookahead tells the pair
        // from the terminator. One character off and the name would be `Ab''` or the ref would be
        // rejected outright.
        { "'Ab'''!$A$1", "Ab'", NameAreaKind.Rectangle, 1, 1, 1, 1 },

        // Column letters in either case (§4.2): Excel prints such an area.
        { "Sheet1!$a$1", "Sheet1", NameAreaKind.Rectangle, 1, 1, 1, 1 },
        { "Sheet1!$xFd$1", "Sheet1", NameAreaKind.Rectangle, 1, 16384, 1, 16384 },

        // The same production taken to its floor: a sheet whose whole name is one apostrophe.
        { "''''!$A$1", "'", NameAreaKind.Rectangle, 1, 1, 1, 1 },
    };

    public static TheoryData<string> Rejected => new()
    {
        // Not a reference at all.
        string.Empty,
        "0.19",
        "\"text\"",
        "OFFSET(Sheet1!$A$1,0,0,10,3)",
        "SUM(Sheet1!$A$1:$A$9)",

        // No sheet part: the grammar's `ref` requires one.
        "$A$1",
        "$A$1:$B$5",

        // A partial area is not an area.
        "Sheet1!",
        "Sheet1!$A",
        "Sheet1!$1",
        "Sheet1!$A$",

        // The two ends of a range must be the same shape.
        "Sheet1!$A$1:$B",
        "Sheet1!$A:$3",
        "Sheet1!$1:$A",

        // Three ends are not two.
        "Sheet1!$A$1:$B$5:$C$7",

        // Outside the addressable range (§4.2).
        "Sheet1!$XFE$1",
        "Sheet1!$ZZZ$1",
        "Sheet1!$AAAA$1",
        "Sheet1!$A$1048577",
        "Sheet1!$A$0",
        "Sheet1!$0:$3",

        // A row number far wider than an int. §4.2's range refuses it either way; what is pinned
        // is that it is refused rather than wrapped — the digits are accumulated by hand precisely
        // so a hostile file cannot overflow its way back inside the range.
        "Sheet1!$A$99999999999999999999",

        // The area has no whitespace production.
        "Sheet1! $A$1",
        "Sheet1!$A$1 ",
        "Sheet1!$A $1",

        // "(',' ref)*" — a separator with nothing after it is not a ref.
        "Sheet1!$A$1,",
        "Sheet1!$A$1,,Sheet1!$C$1",

        // An unterminated or empty quoted name.
        "'Unclosed!$A$1",
        "''!$A$1",

        // A $ introducing nothing.
        "Sheet1!$$1",
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public void The_grammar_accepts(
        string text,
        string sheet,
        NameAreaKind kind,
        int fromRow,
        int fromColumn,
        int toRow,
        int toColumn)
    {
        DefinedNameGrammar.TryParse(text, out IReadOnlyList<NameArea>? areas).ShouldBeTrue(text);

        NameArea area = areas.ShouldNotBeNull().ShouldHaveSingleItem();
        area.Sheet.ShouldBe(sheet, text);
        area.Kind.ShouldBe(kind, text);
        area.Range.ShouldBe(
            new CellRange(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn)),
            text);
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public void The_grammar_rejects(string text)
    {
        DefinedNameGrammar.TryParse(text, out IReadOnlyList<NameArea>? areas).ShouldBeFalse(text);
        areas.ShouldBeNull(text);
    }

    [Fact]
    public void A_union_keeps_its_refs_in_the_order_written()
    {
        DefinedNameGrammar.TryParse(
            "Sheet1!$A$1:$F$40,Sheet1!$H$1:$M$40",
            out IReadOnlyList<NameArea>? areas).ShouldBeTrue();

        // "union = multiple print areas, each paginated separately by the layout module" — so the
        // order is part of the meaning, not an implementation detail.
        areas.ShouldNotBeNull().Select(static area => area.Range.From.Col1).ShouldBe([1, 8]);
    }

    [Fact]
    public void A_union_may_mix_the_three_area_shapes()
    {
        DefinedNameGrammar.TryParse("S!$1:$2,S!$A:$B,S!$D$4", out IReadOnlyList<NameArea>? areas)
            .ShouldBeTrue();

        areas.ShouldNotBeNull().Select(static area => area.Kind).ShouldBe([
            NameAreaKind.RowRange,
            NameAreaKind.ColumnRange,
            NameAreaKind.Rectangle,
        ]);
    }

    [Fact]
    public void The_refs_of_a_union_may_name_different_sheets()
    {
        DefinedNameGrammar.TryParse("'One'!$A$1,Two!$B$2", out IReadOnlyList<NameArea>? areas)
            .ShouldBeTrue();

        // Resolution is the consumer's: this type answers whether the text denotes literal areas,
        // not whether the workbook has the sheets they name.
        areas.ShouldNotBeNull().Select(static area => area.Sheet).ShouldBe(["One", "Two"]);
    }

    [Fact]
    public void Whitespace_around_the_separators_lands_inside_the_unquoted_sheet_name()
    {
        // The same OPEN-18 silence as the 3-D case, from the other side: whitespace is not one of
        // the three characters the grammar spends, so a space before the '!' or after a ',' is part
        // of the name rather than a rejection. Which is the forgiving direction where it matters —
        // a producer that writes "A!$A$1, A!$C$1" still gets both rectangles, and FS-03 §4.1
        // matches a print area by @localSheetId rather than by the name in the ref.
        DefinedNameGrammar.TryParse("Sheet1!$A$1, Sheet1!$C$1", out IReadOnlyList<NameArea>? areas)
            .ShouldBeTrue();

        areas.ShouldNotBeNull().Select(static area => area.Sheet).ShouldBe(["Sheet1", " Sheet1"]);
        areas.Select(static area => area.Range.From.Col1).ShouldBe([1, 3]);
    }

    [Fact]
    public void A_3D_reference_parses_as_a_sheet_name_no_sheet_has()
    {
        // §4.6 defines no `unquoted-name`, so only the three characters the grammar itself spends
        // are excluded — and ':' is not one of them. The consequence is pinned here rather than
        // narrowed by a sheet-naming rule the FS does not state (FS-01 OPEN-18): the areas are
        // recorded honestly and no sheet in the workbook answers to that name.
        DefinedNameGrammar.TryParse("Sheet1:Sheet3!$A$1", out IReadOnlyList<NameArea>? areas)
            .ShouldBeTrue();

        areas.ShouldNotBeNull().ShouldHaveSingleItem().Sheet.ShouldBe("Sheet1:Sheet3");
    }

    [Fact]
    public void Parsing_the_same_text_twice_gives_the_same_areas()
    {
        const string text = "'Data Sheet'!$B$2:D10,Sheet1!$1:$3";

        DefinedNameGrammar.TryParse(text, out IReadOnlyList<NameArea>? first).ShouldBeTrue();
        DefinedNameGrammar.TryParse(text, out IReadOnlyList<NameArea>? second).ShouldBeTrue();

        // FS-01 §7: parsing is a pure function of the input bytes. NameArea is a record, so this
        // compares by value.
        first.ShouldNotBeNull().ShouldBe(second.ShouldNotBeNull());
    }

    [Theory]

    // The second ref is not a reference at all.
    [InlineData("Sheet1!$A$1,OFFSET(Sheet1!$A$1,0,0,2,2)")]

    // The second ref is a reference outside §4.2's range.
    [InlineData("Sheet1!$A$1,Sheet1!$XFE$1")]

    // The second ref names an area of two different shapes.
    [InlineData("Sheet1!$A$1,Sheet1!$A:$3")]

    // The failure is in the middle, so a parser that stopped at the first problem and kept what
    // it had would still be holding one good rectangle.
    [InlineData("Sheet1!$A$1,Sheet1!nonsense,Sheet1!$C$3")]
    public void One_bad_ref_rejects_the_whole_union_rather_than_half_of_it(string text)
    {
        // `refUnion := ref (',' ref)*` matches the whole text or none of it, and the consequence
        // is a fidelity one: a partially accepted union would hand FS-03 §4.1 a print area that
        // covers some of what the file asked for and paginate it as though it were all of it —
        // silently, because the name would look resolved. §4.6's answer to a text that does not
        // match is W1023 for the whole name, so `Areas` has to come back empty.
        DefinedNameGrammar.TryParse(text, out IReadOnlyList<NameArea>? areas).ShouldBeFalse(text);
        areas.ShouldBeNull(text);

        new DefinedName(DefinedName.PrintArea, 0, text, areas ?? [])
            .IsReferenceUnion.ShouldBeFalse(text);
    }

    [Fact]
    public void Null_text_is_refused_rather_than_read_as_empty()
    {
        Should.Throw<ArgumentNullException>(() =>
            DefinedNameGrammar.TryParse(null!, out IReadOnlyList<NameArea>? _));
    }
}
