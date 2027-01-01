namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>CfFormulaScan</c> — FS-04 §4's <b>Open 44</b> detection: does a <c>formula</c> cfvo's text
/// carry a relative reference, and therefore get refused "before the engine is asked"?
/// </summary>
/// <remarks>
/// <para><b>Why the scan is unit-tested and not only driven through the fixture.</b>
/// <c>CF/cfvo-formula</c>'s block F states <em>one</em> relative reference, <c>A2</c>, which is one
/// spelling of three — and the two the fixture cannot reach are the ones an ordinary threshold is
/// written with. <c>=MAX(A:A)</c> is a whole-column band and <c>=MAX(1:1)</c> a whole-row one; both
/// re-anchor under §5.1's Δ exactly as a cell reference does, and both were read as carrying no
/// reference at all before this suite existed. A fixture row for each would be a second workbook to
/// author and a second Excel probe to run, for a claim about characters.</para>
/// <para><b>What the scan may and may not be.</b> FS-11 §1 constraint 1 permits tokenising "for
/// <em>detection</em> only"; every row below is a yes/no about <c>$</c> markers over a linear walk,
/// and nothing here computes, resolves or builds a tree. The direction of the errors is stated too:
/// the class errs toward <em>refusing</em>, so a false positive costs one rule's formatting with a
/// W2501 naming it while a false negative silently paints a threshold resolved at the wrong
/// address.</para>
/// </remarks>
public sealed class CfFormulaScanTests
{
    [Theory]
    [InlineData("MAX(A1:A9)", "the first cell of a range is a relative reference")]
    [InlineData("A1", "the bare cell")]
    [InlineData("$A1", "an absolute column and a relative row")]
    [InlineData("A$1", "a relative column and an absolute row")]
    [InlineData("MAX(A:A)", "Open 44's whole-column band, which $A:$A is the absolute spelling of")]
    [InlineData("MAX($A:A)", "one marker of the band's two")]
    [InlineData("MAX(A:$A)", "the other one")]
    [InlineData("SUM(1:1)", "the whole-row band")]
    [InlineData("SUM($3:7)", "one marker of the row band's two")]
    [InlineData("MAX(Sheet2!A1)", "the reference after a sheet qualifier")]
    [InlineData("MAX('Na me'!B2)", "and after a quoted one")]
    [InlineData("MAX($A$1:B2)", "a range whose second cell is relative")]
    [InlineData("MAX(XFD1048576)", "the last cell of the grid")]
    public void A_relative_reference_is_detected(string formulaText, string why)
    {
        // FS-04 §4: "a `formula` cfvo whose text carries ANY relative reference is refused before
        // the engine is asked, with W2501 naming the cfvo, and the rule is not applied."
        CfFormulaScan.CarriesRelativeReference(formulaText).ShouldBeTrue(why);
    }

    [Theory]
    [InlineData("$A$1", "both markers present")]
    [InlineData("MAX($A$1:$B$2)", "a wholly absolute range")]
    [InlineData("MAX($A:$A)", "the absolute spelling of the column band")]
    [InlineData("SUM($1:$1)", "and of the row band")]
    [InlineData("42", "a bare number states no reference")]
    [InlineData("1.5", "nor does a decimal")]
    [InlineData("1048576", "nor does a row number with nothing after it")]
    [InlineData("MAX(MyName)", "a defined name")]
    [InlineData("MAX(Sales.Q1)", "a dotted name whose tail is A1-shaped")]
    [InlineData("MAX(Größe1)", "a name with a non-ASCII letter in it, whose tail is A1-shaped")]
    [InlineData("MAX(Ölpreis2)", "and one that begins with one")]
    [InlineData("MAX(बिक्रीQ1)", "a name whose last sign before the A1-shaped tail is a vowel sign")]
    [InlineData("MAX(Käse1)", "a name whose dots are a sign of their own")]
    [InlineData("MAX(m²A1)", "a name with a sign that is neither letter nor digit")]
    [InlineData("MAX(A1²)", "and one whose head is A1-shaped")]
    [InlineData("MAX(Rate?Q1)", "a question mark in a name")]
    [InlineData("LOG10($A$1)", "a function name whose tail is A1-shaped")]
    [InlineData("MAX(My_B2)", "an underscored name")]
    [InlineData("MAX(\\Rate1)", "a backslash starts a name and does not end a token")]
    [InlineData("\"A1\"", "a quoted literal is text")]
    [InlineData("\"say \"\"A1\"\"\"", "including one with a doubled quote in it")]
    [InlineData("MAX(AAAA1)", "four column letters address no column")]
    [InlineData("MAX(A12345678)", "eight row digits address no row")]
    [InlineData("MAX(A$)", "a column with a stray marker and no row")]
    public void No_relative_reference_is_detected(string formulaText, string why)
    {
        // The other side of Open 44: a threshold this answers `false` for goes on to the preflight,
        // so a false positive here is a rule refused for a cause that did not fire — the defect the
        // non-ASCII rows above are on this list for.
        CfFormulaScan.CarriesRelativeReference(formulaText).ShouldBeFalse(why);
    }

    [Fact]
    public void An_unterminated_literal_swallows_the_rest_rather_than_reading_into_it()
    {
        // The scan is not the front that judges the file — FS-11 §2.7 (c) row 7 leaves a malformed
        // formula to the engine's parser — so everything after an opening quote with no closing one
        // is inside it and no reference is read out of it.
        CfFormulaScan.CarriesRelativeReference("\"A1").ShouldBeFalse();
        CfFormulaScan.CarriesRelativeReference("MAX(\"unterminated, A1").ShouldBeFalse();
    }

    [Fact]
    public void The_scan_refuses_a_null_text_rather_than_answering_about_one()
    {
        Should.Throw<ArgumentNullException>(() => CfFormulaScan.CarriesRelativeReference(null!))
            .ParamName.ShouldBe("formulaText");
    }
}
