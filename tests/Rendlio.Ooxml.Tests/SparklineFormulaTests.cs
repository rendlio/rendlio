using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-04 §9.1's <c>xm:f</c> grammar — one optionally sheet-qualified rectangle — asserted over the
/// text alone.
/// </summary>
/// <remarks>
/// <para><b>Why the grammar has a suite of its own, and why the refusals are not all in a
/// fixture.</b> One of them cannot be: desktop Excel refuses to load a package whose <c>xm:f</c> is a
/// function, measured on its own with every other group removed
/// (<c>docs/internal/oracle-probes/FS-04-sparklines.md</c> §6), so a committed workbook stating it
/// would owe <c>spec/excel-verdicts.json</c> a <c>refuses-by-design</c> row that misdescribes what
/// the fixture is about. The grammar is a function of a string, so a string is what tests it —
/// which is where a grammar belongs anyway, and the same reading
/// <c>spec/fixtures/CF/sparkline-unsupported/README.md</c> records.</para>
/// </remarks>
public sealed class SparklineFormulaTests
{
    [Theory]
    [InlineData("Sheet1!A1:F1", "Sheet1", 1, 1, 1, 6)]
    [InlineData("Spark!A1:A6", "Spark", 1, 1, 6, 1)]
    [InlineData("Sheet1!$A$1:$F$1", "Sheet1", 1, 1, 1, 6)]
    [InlineData("'Odd name'!B2:D4", "Odd name", 2, 2, 4, 4)]
    [InlineData("'It''s here'!B2:B2", "It's here", 2, 2, 2, 2)]
    [InlineData("Sheet1!C3", "Sheet1", 3, 3, 3, 3)]
    public void A_sheet_qualified_rectangle_parses_to_that_sheet_and_that_range(
        string formula,
        string sheet,
        int fromRow,
        int fromColumn,
        int toRow,
        int toColumn)
    {
        // §9.1: "a single optionally-sheet-qualified rectangle". The quoted forms and the `$`
        // markers come free with FS-01 §4.6's production, which this delegates to rather than
        // re-implementing — a second answer to "what is a sheet name" is what that reuse avoids.
        SparklineFormula.Parse(formula, out string? parsed, out CellRange? source).ShouldBeTrue(formula);
        parsed.ShouldBe(sheet);
        source.ShouldBe(new CellRange(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn)));
    }

    [Theory]
    [InlineData("A1:F1", 1, 1, 1, 6)]
    [InlineData("B2", 2, 2, 2, 2)]
    public void An_unqualified_rectangle_parses_with_no_sheet_name(
        string formula,
        int fromRow,
        int fromColumn,
        int toRow,
        int toColumn)
    {
        // §9.1 admits `A1:F1` "with no qualifier, meaning the sparkline's own sheet", and FS-01
        // §4.6's own production does NOT — its `ref` requires the `sheet '!'` prefix. So this arm is
        // §9.1's alone, and a null sheet name is how it says "the sparkline's own".
        SparklineFormula.Parse(formula, out string? sheet, out CellRange? source).ShouldBeTrue(formula);
        sheet.ShouldBeNull();
        source.ShouldBe(new CellRange(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn)));
    }

    [Theory]

    // A function. THE construct desktop Excel refuses to load a package over, which is why it is
    // asserted here and in no committed workbook (see this class's remarks).
    [InlineData("SUM(Sheet1!A1:F1)")]
    [InlineData("Sheet1!A1:F1*2")]

    // A defined name: text §9.1's grammar never accepts. Told apart from a rectangle on a missing
    // sheet, which IS accepted here and refused later — SparklineValues owns that one.
    [InlineData("SparkRange")]

    // A union. §4.6's production admits one and §9.1 does not: there is no single rectangle for
    // §9.3 to walk in reading order.
    [InlineData("Sheet1!A1:B2,Sheet1!C1:D2")]

    // Whole-row and whole-column areas. §4.6 admits both; §9.1 refuses them rather than clamping,
    // because §9.4's `n` would be 16 384 or 1 048 576 from data the file did not mean to plot.
    [InlineData("Sheet1!A:C")]
    [InlineData("Sheet1!1:3")]

    // An empty element — §9.2's "a sparkline with no xm:f at all carries the empty string".
    [InlineData("")]

    // Whitespace INSIDE the area. §4.6 has no whitespace production and §9.1 adds none, so this
    // fails on the area rather than on the sheet part — unlike the leading-space case below, which
    // the sheet production swallows.
    [InlineData("Sheet1!A1 : F1")]

    // An EMPTY sheet name. The boundary of the row below it: §4.6's `unquoted-name` admits almost
    // any character but not none of them, so `!A1:F1` fails where `[1]Sheet1!A1:F1` parses.
    [InlineData("!A1:F1")]
    public void Anything_outside_the_grammar_is_refused_whole(string formula)
    {
        SparklineFormula.Parse(formula, out string? sheet, out CellRange? source).ShouldBeFalse(formula);

        // Both out-parameters are null on a refusal, not just the range: a caller that saw a sheet
        // name survive a failed parse could report the wrong sheet in §9.6's detail.
        sheet.ShouldBeNull(formula);
        source.ShouldBeNull(formula);
    }

    [Theory]
    [InlineData("[1]Sheet1!A1:F1", "[1]Sheet1")]
    [InlineData(" Sheet1!A1:F1", " Sheet1")]
    public void A_reference_no_sheet_can_be_named_after_parses_as_that_name_and_is_refused_later(
        string formula,
        string sheet)
    {
        // §9.1's second bullet, asserted rather than assumed. FS-01 §4.6's `unquoted-name` admits
        // every character but `!`, `,` and `'` (OPEN-18 records the consequence), so an external
        // reference and a leading space are both read as *sheet names* — this grammar has no way to
        // tell them from an oddly-named sheet, and inventing one here would narrow a production
        // shared with defined names.
        //
        // The refusal is real and it is §9.3's: no workbook holds a sheet by these names, so
        // SparklineValues returns null and §9.6 records `unsupported`. Two sentences, one outcome —
        // and this row is what stops the FS sentence quietly becoming false.
        SparklineFormula.Parse(formula, out string? parsed, out CellRange? source).ShouldBeTrue(formula);
        parsed.ShouldBe(sheet);
        source.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(1, 6)));
    }

    [Fact]
    public void The_corners_are_ordered_however_the_reference_spells_them()
    {
        // `F1:A1` names the same rectangle as `A1:F1`, and §9.3 walks the range in reading order —
        // which is only well defined once From is the top-left. A1Reference orders them; this pins
        // that the sparkline path goes through it rather than trusting the file's spelling.
        SparklineFormula.Parse("Sheet1!F3:A1", out _, out CellRange? source).ShouldBeTrue();
        source.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(3, 6)));
    }

    [Fact]
    public void Parsing_a_null_formula_is_an_argument_error_rather_than_a_refusal()
    {
        // The reader never passes null — §9.2's `Formula` is "never null: a sparkline with no xm:f
        // at all carries the empty string" — so a null here is a caller's bug and not an input's,
        // and the empty string is the one that means "the file said nothing".
        Should.Throw<ArgumentNullException>(static () => SparklineFormula.Parse(null!, out _, out _));
    }
}
