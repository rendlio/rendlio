using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.6: a print area that is a formula, against what Excel printed for the same formula over the same cells.
/// </summary>
/// <remarks>
/// Every row of <see cref="A_formula_gives_the_area_that_Excel_prints"/> and of
/// <see cref="A_formula_that_gives_no_area_leaves_the_name_without_one"/> was printed by Excel 16.0.20625 on
/// 30 December 2026, and those with names beside a colon or in other scripts on 1 January 2027; the area is read off its
/// page. The cells: <c>A1:C40</c> hold ten times the row and 0, 1 or 2; E falls and has two equal numbers and texts
/// behind them; F is not sorted; G holds texts and a hole; H one value of each kind; I rises; K is empty.
/// </remarks>
public sealed class PrintAreaFormulaTests
{
    private static readonly (string Name, int? Sheet, string Text)[] OtherNames =
    [
        ("Global", null, "S!$A$1:$B$6"),
        ("Global_High", null, "MATCH(155,S!$A:$A)-10"),
        ("เริ่มที่นี่", null, "S!$A$1"),
        ("ได้", null, "S!$A:$B"),
        ("Zeilen²", null, "S!$1:$4"),
        ("\\Zeilen", null, "S!$1:$4"),
        ("Höhe_m²", null, "4"),
        ("First", null, "S!$A$1"),
        ("Final", null, "S!$B$4"),
        ("Final", 0, "S!$B$9"),
        ("Own", 0, "S!$B$9"),
        ("Tax", null, "S!$B$4"),
        ("High", null, "3"),
        ("High", 0, "7"),
        ("Deep", 0, "6"),
        ("Both", 0, "6"),
        ("Both", null, "4"),
        ("Outer", null, "OFFSET(S!$A$1,0,0,Inner+1,2)"),
        ("Inner", null, "IF(Global_High>1,Global_High,9)"),
        ("Copied", null, "IFERROR(S!$A$1:$B$5,1)"),
        ("Itself", null, "Itself+1"),
        ("Twice", null, "Twice+Twice"),
        ("Lines", null, "ROW(S!$A$2:$A$9)"),
        ("ToLine", null, "OFFSET(S!$A$1,0,0,ROW(S!$A$9),2)"),
        ("LinesOf", null, "ROWS(OFFSET(S!$A$1,0,0,ROW(S!$A$2:$A$9),1))"),
        ("Two", null, "S!$A$1:$A$3,S!$C$1:$C$3"),
    ];

    /// <summary>How many rows <c>OFFSET(S!$A$1,0,0,…,2)</c> takes says what a function or an operator gave.</summary>
    [Theory]
    [InlineData("COUNT(S!$H$1:$H$6)", 2)]
    [InlineData("COUNTA(S!$H$1:$H$7)", 6)]
    [InlineData("COUNTA(S!$G:$G,S!$F$1:$F$3,1)", 9)]
    [InlineData("MAX(S!$F:$F)", 9)]
    [InlineData("MIN(S!$F$1:$F$4)", 2)]
    [InlineData("SUM(S!$F$1:$F$3)", 16)]
    [InlineData("SUM(S!$H$1:$H$3)", 7)]
    [InlineData("MAX(S!$G:$G)+4", 4)]
    [InlineData("MAX(S!$K$1:$K$5)+5", 5)]
    [InlineData("COUNT(\"7\",2)+4", 6)]
    [InlineData("ROW(S!$C$7)", 7)]
    [InlineData("ROW(S!$C$7:$C$9)", 7)]
    [InlineData("ROW(S!$7:$7)", 7)]
    [InlineData("ROW(S!$4:$9)", 4)]
    [InlineData("ROW()+3", 4)]
    [InlineData("ROWS(S!$B$3:$C$9)", 7)]
    [InlineData("COLUMN(S!$F$1)", 6)]
    [InlineData("COLUMN(S!$F$1:$H$1)", 6)]
    [InlineData("COLUMNS(S!$B$3:$F$9)", 5)]
    [InlineData("IF(AND(S!$F$1=5,S!$F$2>8),4,9)", 4)]
    [InlineData("IF(OR(S!$F$1=4,FALSE),4,9)", 9)]
    [InlineData("IF(NOT(S!$H$3),4,9)", 9)]
    [InlineData("IF(TRUE,4,9)", 4)]
    [InlineData("IF(S!$K$1,4,9)", 9)]
    [InlineData("4+S!$H$3", 5)]
    [InlineData("S!$H$2", 7)]
    [InlineData("INT(-4.5)+12", 7)]
    [InlineData("S!$H$6+4", 6)]
    [InlineData("IFERROR(1/0,6)", 6)]
    [InlineData("IFERROR(4,6)", 4)]
    [InlineData("IFERROR(MATCH(\"x\",S!$F:$F,0),5)", 5)]
    [InlineData("IFERROR(S!$F$4,1)", 7)]
    [InlineData("IF(IFERROR(S!$K$1,1)=\"\",4,9)", 4)]
    [InlineData("IF(IFERROR(S!$K$1,1)=0,4,9)", 4)]
    [InlineData("COUNTA(IFERROR(S!$A$1:$A$6,S!$A$1))", 6)]
    [InlineData("MAX(IFERROR(S!$F$1:$F$4,1))", 9)]
    [InlineData("ROWS(IFERROR(S!$A$1:$B$7,1))", 7)]
    [InlineData("COLUMNS(IFERROR(S!$A$1:$C$7,1))", 3)]
    [InlineData("MATCH(2,IFERROR(S!$F$1:$F$4,1),0)", 3)]
    [InlineData("INDEX(IFERROR(S!$F$1:$F$4,1),3)+1", 3)]
    [InlineData("2+3*2", 8)]
    [InlineData("9-2-3", 4)]
    [InlineData("12/2/3", 2)]
    [InlineData("-2^2+3", 7)]
    [InlineData("2^2^2/2", 8)]
    [InlineData("800%", 8)]
    [InlineData("--7", 7)]
    [InlineData("1&2", 12)]
    [InlineData("IF(3<4,4,9)", 4)]
    [InlineData("IF(4<=4,4,9)", 4)]
    [InlineData("IF(3>=4,4,9)", 9)]
    [InlineData("IF(3<>4,4,9)", 4)]
    [InlineData("IF(S!$G$2=\"APPLE\",4,9)", 4)]
    [InlineData("IF(\"1\">2,4,9)", 4)]
    [InlineData("IF(S!$H$2=7,4,9)", 9)]
    [InlineData("IF(S!$K$1=0,4,9)", 4)]
    [InlineData("IF(S!$K$1=\"\",4,9)", 4)]
    [InlineData("IF(S!$H$3>99,4,9)", 4)]
    [InlineData("\" 4 \"+1", 5)]
    [InlineData("\"007\"", 7)]
    [InlineData("MATCH(7,S!$F:$F,0)", 4)]
    [InlineData("MATCH(70,S!$E$1:$E$7,0)", 2)]
    [InlineData("MATCH(\"PEAR\",S!$G$1:$G$9,0)", 3)]
    [InlineData("MATCH(\"plum\",S!$G$1:$G$9,0)", 6)]
    [InlineData("MATCH(9.99E+307,S!$F:$F)", 6)]
    [InlineData("MATCH(\"zzz\",S!$G:$G)", 6)]
    [InlineData("MATCH(1E+99,S!$1:$1)", 9)]
    [InlineData("MATCH(155,S!$A:$A)", 15)]
    [InlineData("MATCH(-50,S!$I$1:$I$7,1)", 5)]
    [InlineData("MATCH(-60,S!$I$1:$I$7,1)", 3)]
    [InlineData("MATCH(0.01,S!$E:$E,-1)", 6)]
    [InlineData("MATCH(70,S!$E$1:$E$7,-1)", 2)]
    [InlineData("MATCH(60,S!$E$1:$E$7,-1)", 3)]
    [InlineData("MATCH(-3,S!$E$1:$E$7,-1)", 7)]
    [InlineData("MATCH(4,S!$F$1:$F$6,-1)", 2)]
    [InlineData("High", 3)]
    [InlineData("S!High", 7)]
    [InlineData("gLOBAL_high", 5)]
    public void A_function_gives_the_number_that_Excel_works_with(string height, int rows) =>
        AreasOf(RowsOf(height)).ShouldBe(["S!A1:B" + rows.ToString(CultureInfo.InvariantCulture)]);

    [Theory]
    [InlineData("S!$A$1:INDEX(S!$A$9:$F$9,2)", "A1:B9")]
    [InlineData("S!$A$1:INDEX(S!$A:$C,9.8,2.8)", "A1:B9")]
    [InlineData("INDEX(S!$A$1:$C$20,0,2)", "B1:B20")]
    [InlineData("INDEX(S!$A$1:$C$20,9,0)", "A9:C9")]
    [InlineData("OFFSET(S!$A$1:$B$6,2,1,,1)", "B3:B8")]
    [InlineData("OFFSET(S!$A$1:$B$6,0,0,4)", "A1:B4")]
    [InlineData("OFFSET(S!$A$1,,,4,2)", "A1:B4")]
    [InlineData("OFFSET(OFFSET(S!$A$1,1,0,9,3),0,0,5,2)", "A2:B6")]
    [InlineData("OFFSET(S!$2:$3,1,0)", "A3:XFD4")]
    [InlineData("OFFSET(S!$A$1,0,0,1048576,2)", "A1:B1048576")]
    [InlineData("OFFSET(S!$A$1,0,0,4,16384)", "A1:XFD4")]
    [InlineData("CHOOSE(2.9,S!$A$1:$B$5,S!$A$1:$C$9)", "A1:C9")]
    [InlineData("INDIRECT(\"$A$1:$B$\"&S!$F$2)", "A1:B9")]
    [InlineData("INDIRECT(\"Global\")", "A1:B6")]
    [InlineData("INDIRECT(\"S!a1:b6\")", "A1:B6")]
    [InlineData("OFFSET(S!A1,0,0,4,2)", "A1:B4")]
    [InlineData("OFFSET(S!$A1,0,0,4,2)", "A1:B4")]
    [InlineData("offset(S!$A$1,0,0,counta(S!$G:$G),2)", "A1:B5")]
    [InlineData(" OFFSET( S!$A$1 , 0,0, 4 ,2 ) ", "A1:B4")]
    [InlineData("IF(S!$F$1=5,S!$A$1:$B$4,#REF!)", "A1:B4")]
    [InlineData("(S!$A$1:$B$4,(S!$A$6:$B$7,S!$A$9:$B$9))", "A1:B4 A6:B7 A9:B9")]
    [InlineData("S!$A$3:S!$B$4:S!$A$7", "A3:B7")]
    [InlineData("Outer", "A1:B6")]
    [InlineData("OFFSET(เริ่มที่นี่,0,0,Höhe_m²,2)", "A1:B4")]
    [InlineData("INDIRECT(\"Zeilen²\")", "A1:XFD4")]
    [InlineData("ได้ Zeilen²", "A1:B4")]
    [InlineData("ได้ \\Zeilen", "A1:B4")]
    [InlineData("First:Final", "A1:B4")]
    [InlineData("S!$A$1:Final", "A1:B4")]
    [InlineData("S!$A$1:S!Final", "A1:B9")]
    [InlineData("First:S!$C$3:Final", "A1:C4")]
    [InlineData("S!$A$1:Tax", "A1:B4")]
    [InlineData("OFFSET(Tax,-3,-1,4,2)", "A1:B4")]
    [InlineData("OFFSET(S!$A$1,0,0,ROW(Tax),2)", "A1:B4")]
    [InlineData("S!$A:$B Tax", "B4:B4")]
    public void A_formula_gives_the_area_that_Excel_prints(string formula, string areas) =>
        string.Join(' ', AreasOf(formula)).ShouldBe("S!" + areas.Replace(" ", " S!", StringComparison.Ordinal));

    /// <summary>Excel prints the whole sheet for each of these: the name gives an error, or a value that is no area.</summary>
    [Theory]
    [InlineData("OFFSET(S!$A$1,0,0,MAX(S!$H:$H),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,IF(S!$F$1=4,3),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,IF(\"x\",4,9),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,-5.9,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,IF(S!$H$4=1,4,9),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MATCH(4,S!$F:$F,0),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MATCH(5,S!$A:$A),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MATCH(95,S!$E$1:$E$7,-1),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MATCH(20,S!$A:$B,0),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,Deep,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,INDIRECT(\"Both\"),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,Nowhere,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,0,2)")]
    [InlineData("OFFSET(S!$XFD$1,0,0,4,2)")]
    [InlineData("OFFSET((S!$A$1,S!$B$1),0,0,4,2)")]
    [InlineData("S!$A$1:INDEX(S!$A$1:$C$20,9)")]
    [InlineData("S!$A$1:INDEX(S!$A$1:$C$20,21,1)")]
    [InlineData("CHOOSE(3,S!$A$1:$B$5,S!$A$1:$C$9)")]
    [InlineData("S!$A$1:$B$4 S!$C$1:$C$5")]
    [InlineData("'gone'!$A$1:$B$4 'gone'!$A$1")]
    [InlineData("IFERROR(S!$A$1:$B$5,S!$A$1:$B$6)")]
    [InlineData("IFERROR(IFERROR(S!$A$1:$B$5,1),2)")]
    [InlineData("IFERROR(1/0,S!$A$1:$B$5)")]
    [InlineData("IFERROR(S!$H$4,S!$A$1:$B$5)")]
    [InlineData("IFERROR(OFFSET(S!$A$1,0,0,5,2),S!$A$1:$B$6)")]
    [InlineData("IFERROR(S!$B$2,S!$A$1)")]
    [InlineData("IF(TRUE,IFERROR(S!$A$1:$B$5,1),S!$A$1:$B$7)")]
    [InlineData("CHOOSE(1,IFERROR(S!$A$1:$B$5,1))")]
    [InlineData("INDEX(IFERROR(S!$A$1:$B$5,1),0,0)")]
    [InlineData("INDEX(IFERROR(S!$A$1:$B$5,1),2,1)")]
    [InlineData("Copied")]
    [InlineData("S!$A$1:Own")]
    public void A_formula_that_gives_no_area_leaves_the_name_without_one(string formula) => AreasOf(formula).ShouldBeEmpty();

    /// <summary>
    /// What is not told although Excel finds an answer: it halves a list that is not sorted, it reads a point in a
    /// text in the language of the user, and <c>IFERROR</c> makes noughts of empty cells and its second argument of
    /// errors. And what is no formula at all.
    /// </summary>
    [Theory]
    [InlineData("OFFSET(S!$A$1,0,0,MATCH(6,S!$F$1:$F$6,1),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,\"4.5\"+1,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,COUNTA(IFERROR(S!$G$1:$G$6,1)),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,COUNT(IFERROR(S!$H$1:$H$6,1)),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,COUNTA(IFERROR(S!$G:$G,1)),2)")]
    [InlineData("S!$A$1:IFERROR(S!$B$5,1)")]
    [InlineData("S!$A$1:$B$2,IFERROR(S!$A$1:$B$5,1)")]
    [InlineData("OFFSET(IFERROR(S!$A$1:$B$2,1),0,0,4,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,COUNTA(SUBTOTAL(3,S!$A:$A)),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,SUBTOTAL(3,S!$A:$A),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,TODAY()-46000,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,1E+999,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,1E+300*1E+300,2)")]
    [InlineData("OFFSET(S!$A$1,1E+21,0)")]
    [InlineData("OFFSET(S!$A$1,0,0,4,2")]
    [InlineData("OFFSET(S!$A$1,0,0,4,2))")]
    [InlineData("OFFSET(S!$A$1,0,0,4,2)+")]
    [InlineData("OFFSET()")]
    [InlineData("\"S!$A$1")]
    [InlineData("'S")]
    [InlineData("'S'!")]
    [InlineData("S!$A:$2")]
    [InlineData("#")]
    [InlineData(",")]
    [InlineData("()")]
    [InlineData("")]
    public void A_formula_that_cannot_be_told_gives_nothing(string formula) => AreasOf(formula).ShouldBeEmpty();

    /// <summary>
    /// <c>ROW</c> and <c>COLUMN</c> give a number for each row and column. <c>MAX</c> and its like take all of them, through
    /// whatever is worked out with them, and <c>OFFSET</c>, <c>INDEX</c> and <c>INDIRECT</c> take the first
    /// (Excel 16.0.20625, 2027-01-01; some of them over other cells).
    /// </summary>
    [Theory]
    [InlineData("MAX(ROW(S!$A$2:$A$9))", 9)]
    [InlineData("MIN(ROW(S!$A$2:$A$9))", 2)]
    [InlineData("COUNT(ROW(S!$A$2:$A$9))", 8)]
    [InlineData("COUNTA(ROW(S!$A$2:$A$9),1,\"x\")", 10)]
    [InlineData("SUM(ROW(S!$A$2:$A$9)-1)", 36)]
    [InlineData("MAX(ROW(S!$A$2:$F$9))", 9)]
    [InlineData("COUNT(COLUMN(S!$A$2:$F$9))", 6)]
    [InlineData("MAX(ROW(S!$A:$A))/200000", 5)]
    [InlineData("SUM(ROW(S!$A:$A))/10^11", 5)]
    [InlineData("MAX(ROW(S!$A$2:$A$9),COLUMN(S!$A$1:$F$1))", 9)]
    [InlineData("MAX(ROW(S!$A$2:$A$9),)", 9)]
    [InlineData("SUM(MAX(ROW(S!$A$2:$A$9)),ROW(S!$A$1:$A$3))", 15)]
    [InlineData("MAX(-ROW(S!$A$2:$A$9))+12", 10)]
    [InlineData("MAX(ROW(S!$A$2:$A$9)%)*100", 9)]
    [InlineData("MAX(2^ROW(S!$A$2:$A$9))/100", 5)]
    [InlineData("MAX(INT(ROW(S!$A$2:$A$9)/2.5))", 3)]
    [InlineData("MAX(INT((ROW(S!$A$2:$A$9)&\"1\")/3))", 30)]
    [InlineData("MAX(ROW(S!$A$2:$A$9)+COLUMN(S!$A$1:$F$1))", 15)]
    [InlineData("SUM(ROW(S!$A$1:$A$3)+COLUMN(S!$A$1:$B$1))", 21)]
    [InlineData("SUM(ROW(S!$A$1:$A$3)+ROW(S!$B$2:$B$4))", 15)]
    [InlineData("COUNT(ROW(S!$A$1:$A$3)+ROW(S!$B$2:$B$5))", 3)]
    [InlineData("MAX(ROW(S!$A$2:$A$9)-MIN(ROW(S!$A$2:$A$9)))+1", 8)]
    [InlineData("MAX(ROW(S!$A$2:$A$9)-ROW(S!$A$2:$C$2)+1)", 8)]
    [InlineData("COUNT(12/(ROW(S!$A$2:$A$9)-3))", 7)]
    [InlineData("COUNTA(12/(ROW(S!$A$2:$A$9)-3))", 8)]
    [InlineData("MAX(IFERROR(12/(ROW(S!$A$2:$A$9)-3),5))", 12)]
    [InlineData("IFERROR(MAX(12/(ROW(S!$A$2:$A$9)-3)),4)", 4)]
    [InlineData("IFERROR(ROW(S!$A$2:$A$9)/0,3)", 3)]
    [InlineData("COUNT(IFERROR(12/(ROW(S!$A$2:$A$9)-3),S!$K$1))", 8)]
    [InlineData("COUNT(10^ROW(S!$A$300:$A$310))+3", 12)]
    [InlineData("MAX(IF(TRUE,ROW(S!$A$2:$A$9),0))", 9)]
    [InlineData("MAX(IF(ROW(S!$A$2:$A$9)=3,5,3))", 5)]
    [InlineData("IF(ROW(S!$A$2:$A$9)=3,5,3)", 3)]
    [InlineData("IF(ROW()=1,5,3)", 5)]
    [InlineData("MIN(IF(ROW(S!$A$2:$A$9)=3,5))", 5)]
    [InlineData("COUNT(IF(ROW(S!$A$2:$A$9)=3,5))", 1)]
    [InlineData("COUNTA(IF(ROW(S!$A$2:$A$9)=3,5))", 8)]
    [InlineData("COUNT(IF(ROW(S!$A$2:$A$9)=3,,5))", 8)]
    [InlineData("COUNT(IF(ROW(S!$A$2:$A$9)=3,S!$K$1,5))", 8)]
    [InlineData("MAX(IF(ROW(S!$A$2:$A$9)=3,\"x\",5))", 5)]
    [InlineData("IF(MAX(ROW(S!$A$2:$A$9))=9,ROW(S!$A$2:$A$9)+3,7)", 5)]
    [InlineData("COUNT(IF(ROW(S!$A$2:$A$9)>0,ROW(S!$A$1:$A$3),4))", 3)]
    [InlineData("CHOOSE(ROW(S!$A$2:$A$9),4,5,6)", 5)]
    [InlineData("MAX(CHOOSE(ROW(S!$A$1:$A$3),4,5,6))", 6)]
    [InlineData("COUNT(CHOOSE(ROW(S!$A$1:$A$3),4,5))", 2)]
    [InlineData("AND(ROW(S!$A$2:$A$9)>1)+3", 4)]
    [InlineData("AND(ROW(S!$A$2:$A$9)>2)+3", 3)]
    [InlineData("OR(ROW(S!$A$2:$A$9)>8)+3", 4)]
    [InlineData("AND(ROW(S!$A$2:$A$9)-2)+3", 3)]
    [InlineData("AND(IF(ROW(S!$A$2:$A$9)=3,\"x\",1))+3", 4)]
    [InlineData("OR(IF(ROW(S!$A$2:$A$9)=3,\"x\",0))+3", 3)]
    [InlineData("NOT(ROW(S!$A$2:$A$9)-2)+3", 4)]
    [InlineData("MAX(NOT(ROW(S!$A$2:$A$9)-2)+3)", 4)]
    [InlineData("MAX(ROW(S!$A$2)=2)+4", 4)]
    [InlineData("SUM(ROW(S!$A$2:$A$9)=2)+4", 4)]
    [InlineData("SUM((ROW(S!$A$2:$A$9)=2)*1)+4", 5)]
    [InlineData("MAX(ROW(S!$A$2:$A$9)=2,3)", 3)]
    [InlineData("SUM(--(ROW(S!$A$2:$A$9)>5))", 4)]
    [InlineData("SUM((ROW(S!$A$2:$A$9)<4)*ROW(S!$A$2:$A$9))", 5)]
    [InlineData("COUNT(MATCH(ROW(S!$A$1:$A$9),S!$F$1:$F$6,0))", 6)]
    [InlineData("MAX(IFERROR(MATCH(ROW(S!$A$2:$A$9),S!$F$1:$F$6,0),0))", 6)]
    [InlineData("ROW(S!$A$2:$A$9)+ROWS(S!$A$2:$A$9)-1", 9)]
    [InlineData("10-ROW(S!$A$2:$A$9)", 8)]
    [InlineData("INDEX(S!$A$1:$A$9,ROW(S!$A$2:$A$9))/10", 2)]
    [InlineData("MAX(INDEX(S!$F$1:$F$6,ROW(S!$A$1:$A$3))+1)", 6)]
    [InlineData("MAX(OFFSET(S!$F$1,ROW(S!$A$1:$A$3),0),3)", 9)]
    [InlineData("SUM(OFFSET(S!$F$1,ROW(S!$A$1:$A$3),0))", 9)]
    [InlineData("MAX(ROW(OFFSET(S!$A$1,ROW(S!$A$2:$A$9),0)))", 3)]
    [InlineData("MAX(ROWS(S!$A$1:OFFSET(S!$A$1,ROW(S!$A$2:$A$9),0)))", 3)]
    [InlineData("ROWS(OFFSET(S!$A$1,0,0,ROW(S!$A$2:$A$9),1))+1", 3)]
    [InlineData("COUNTA(OFFSET(S!$A$1,0,0,ROW(S!$A$2:$A$9),1))", 2)]
    [InlineData("MAX(ROW(INDIRECT(\"S!1:\"&ROW(S!$A$2:$A$9))))", 2)]
    [InlineData("MAX(Lines)", 9)]
    [InlineData("Lines+2", 4)]
    [InlineData("ROWS(ToLine)", 9)]
    [InlineData("MAX(ROW(ToLine))", 9)]
    public void A_list_of_rows_is_taken_whole_or_by_its_first(string height, int rows) =>
        AreasOf(RowsOf(height)).ShouldBe(["S!A1:B" + rows.ToString(CultureInfo.InvariantCulture)]);

    /// <summary>Half a row goes from its own to the one above it, and half a row upwards to the one below it (Excel 16.0.20625, 2027-01-01).</summary>
    [Theory]
    [InlineData("INDIRECT(\"$A$1:$B$\"&ROW(S!$A$2:$A$9))", "A1:B2")]
    [InlineData("INDIRECT(\"$A$1:$B$\"&MAX(ROW(S!$A$2:$A$9)))", "A1:B9")]
    [InlineData("S!$A$1:INDEX(S!$B:$B,MAX(ROW(S!$A$2:$A$9)))", "A1:B9")]
    [InlineData("INDEX(S!$A$1:$F$20,ROW(S!$A$2:$A$9),0)", "A2:F2")]
    [InlineData("IF(MAX(ROW(S!$A$2:$A$9))=9,S!$A$1:$B$4,S!$A$1:$B$9)", "A1:B4")]
    [InlineData("ToLine", "A1:B9")]
    [InlineData("OFFSET(S!$C$4,0,0,0.5,0.5)", "B3:C4")]
    [InlineData("OFFSET(S!$C$4,0,0,-0.5,-0.5)", "C4:D5")]
    [InlineData("OFFSET(S!$C$4,0,0,0.5,-2)", "B3:C4")]
    [InlineData("OFFSET(S!$C$4:$D$9,0,0,,0.5)", "B4:C9")]
    [InlineData("OFFSET(S!$C$4,0,0,1.5,-1.5)", "C4:C4")]
    [InlineData("OFFSET(S!$C$4,-1.5,-1.5,3,2)", "B3:C5")]
    [InlineData("INDEX(S!$A$1:$B$9,0.5,0)", "A1:B9")]
    [InlineData("INDIRECT(\"$A$1 :$B$5 \")", "A1:B5")]
    public void A_formula_with_a_list_or_a_part_of_a_row_gives_the_area_that_Excel_prints(string formula, string area) =>
        AreasOf(formula).ShouldBe(["S!" + area]);

    /// <summary>
    /// Excel prints the whole sheet for each of these (16.0.20625, 2027-01-01). Chosen by a row, cells are no reference any
    /// more, and for <c>INDIRECT</c> a name that is a formula is none.
    /// </summary>
    [Theory]
    [InlineData("IF(ROW(S!$A$2)=2,S!$A$1:$B$4,S!$A$1:$B$9)")]
    [InlineData("IF(ROW()=1,S!$A$1:$B$4,S!$A$1:$B$9)")]
    [InlineData("IF(ROW(S!$A$2)=2,5,S!$A$1:$B$9)")]
    [InlineData("CHOOSE(COLUMN(S!$B$1),S!$A$1:$B$4,S!$A$1:$B$9)")]
    [InlineData("IF(ROW(S!$A$2:$A$9)=2,S!$A$1,S!$B$1)")]
    [InlineData("IFERROR(INDEX(S!$A$1:$B$9,ROW(S!$A$2:$A$9),0),1)")]
    [InlineData("ROW(S!$A$2:$A$9)")]
    [InlineData("OFFSET(S!$A$1,0,0,MAX(ROW(S!$A$1:$A$3)+ROW(S!$B$2:$B$5)),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MAX(12/(ROW(S!$A$2:$A$9)-3)),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MAX(CHOOSE(ROW(S!$A$1:$A$3),4,5)),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,IFERROR(12/(ROW(S!$A$2:$A$9)-3),4),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,AND(ROW(S!$A$2:$A$9)&\"\")+3,2)")]
    [InlineData("OFFSET(S!$A$1,0,0,MAX(ROW(S!$A$2:$A$9),\"a\"),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,SUM(OFFSET(S!$F$1,ROW(S!$A$1:$A$3),0)+1),2)")]
    [InlineData("OFFSET(S!$A$1,0,0,0.5,2)")]
    [InlineData("OFFSET(S!$A:$A,0,0,0.5,2)")]
    [InlineData("INDEX(S!$A$1:$B$9,-0.5,0)")]
    [InlineData("INDEX(S!$A$1:$B$9,0,-0.01)")]
    [InlineData("S!$A$1:INDEX(S!$B$1:$B$9,-0.5)")]
    [InlineData("INDIRECT(\"ToLine\")")]
    [InlineData("INDIRECT(\"Lines\")")]
    [InlineData("INDIRECT(\"Two\")")]
    [InlineData("INDIRECT(\"S!$A$1:$A$3,S!$C$1:$C$3\")")]
    [InlineData("INDIRECT(\" S!$A$1:$B$5\")")]
    [InlineData("INDIRECT(\"S!$A$1:$B$5:S!$C$9\")")]
    [InlineData("IFERROR(INDIRECT(\"ToLine\"),S!$A$1:$B$5)")]
    public void A_formula_with_a_list_that_gives_no_area_leaves_the_name_without_one(string formula) => AreasOf(formula).ShouldBeEmpty();

    /// <summary>
    /// Inside <c>MAX</c> Excel counts the references that <c>OFFSET</c> makes of a list, and not their rows: 8 and 1 for the
    /// first two. The cells of an area beside a list it takes one by one, which is not read here.
    /// </summary>
    [Theory]
    [InlineData("MAX(ROWS(OFFSET(S!$A$1,0,0,ROW(S!$A$2:$A$9),1)))")]
    [InlineData("MAX(COUNTA(OFFSET(S!$A$1,0,0,ROW(S!$A$9),1)))")]
    [InlineData("MAX(COUNTA(INDIRECT(\"S!A1:A\"&ROW(S!$A$2:$A$9))))")]
    [InlineData("LinesOf")]
    [InlineData("AND(ROWS(OFFSET(S!$A$1,0,0,ROW(S!$A$2:$A$9),1))=2)+3")]
    [InlineData("SUM(IFERROR(OFFSET(S!$F$1,ROW(S!$A$1:$A$3),0),1))")]
    [InlineData("MAX(ROW(S!$A$2:$A$9)*(S!$A$2:$A$9<>\"\"))")]
    [InlineData("ROWS(ROW(S!$A$2:$A$9))")]
    [InlineData("COUNT(MATCH(5,S!$F$1:$F$6,ROW(S!$A$1:$A$2)-1))")]
    [InlineData("ROWS(IF(ROW(S!$A$2)=2,S!$A$1:$B$4,S!$A$1:$B$9))")]
    public void What_else_is_made_of_a_list_is_not_told(string height) => AreasOf(RowsOf(height)).ShouldBeEmpty();

    /// <summary>A list costs its rows times its columns times what each value goes through, and that is asked for before the first.</summary>
    [Fact]
    public void A_list_costs_as_much_as_it_is_long()
    {
        WorkbookModel workbook = Workbook("Global");
        var watch = Stopwatch.StartNew();

        // Seventeen thousand million sums, and the allowance has room for twenty million, however often they are asked for.
        var formulas = new PrintAreaFormula(workbook);
        for (int time = 0; time < 1_000; time++)
        {
            formulas.AreasOf(RowsOf("MAX(ROW(S!$A:$A)+COLUMN(S!$1:$1))"), workbook.Sheets[0]).ShouldBeEmpty();
        }

        formulas.AreasOf("S!$A$1:$B$2", workbook.Sheets[0]).ShouldBeEmpty();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(60));
    }

    /// <summary>Each value of a list is worked out through all its functions, one inside the other, so there is an end to them.</summary>
    [Fact]
    public void A_list_goes_through_as_many_functions_as_calls_can_stand_inside_each_other()
    {
        AreasOf(RowsOf("MAX(ROW(S!$A$1:$A$3)" + Ones(60) + ")")).ShouldBe(["S!A1:B63"]);
        AreasOf(RowsOf("MAX(ROW(S!$A$1:$A$3)" + Ones(64) + ")")).ShouldBeEmpty();
        AreasOf(RowsOf("MAX(ROW(S!$A$1:$A$3)" + Ones(4_000) + ")")).ShouldBeEmpty();

        static string Ones(int times) => string.Concat(Enumerable.Repeat("+1", times));
    }

    /// <summary>
    /// The parts of a table. <c>Orders</c> is A1:C12 with a header and a total row, <c>Bare</c> E1:F4 without either
    /// (Excel 16.0.20625, 2026-12-31; the page is what its cells say).
    /// </summary>
    [Theory]
    [InlineData("Orders[#All]", "A1:C12")]
    [InlineData("Orders[Amount]", "B2:B11")]
    [InlineData("orders[amount]", "B2:B11")]
    [InlineData("Orders[]", "A2:C11")]
    [InlineData("Orders[ [#Data], [Amount] ]", "B2:B11")]
    [InlineData("Orders[[#Headers],[#Data],[Month]:[Amount]]", "A1:B11")]
    [InlineData("Orders[[#Data],[#Totals]]", "A2:C12")]
    [InlineData("Orders[[#All],[Amount]]", "B1:B12")]
    [InlineData("Orders[[Month]:[Amount]]", "A2:B11")]
    [InlineData("Orders[[Amount]:[Month]]", "A2:B11")]
    [InlineData("Orders[Net '#]", "C2:C11")]
    [InlineData("S!$A$1:Orders[[#Totals],[Amount]]", "A1:B12")]
    [InlineData("OFFSET(S!$A$1,0,0,COUNTA(Orders[Amount])+1,2)", "A1:B11")]
    [InlineData("S!$A$1:INDEX(Orders[Amount],3)", "A1:B4")]
    [InlineData("OFFSET(Orders[[#Headers],[Month]],0,0,4,2)", "A1:B4")]
    [InlineData("OFFSET(Orders[#Headers],1,0,5)", "A2:C6")]
    [InlineData("OFFSET(S!$A$1,0,0,MAX(ROW(Orders[#All])),2)", "A1:B12")]
    [InlineData("OFFSET(S!$A$1,0,0,ROW(Orders[Amount])+ROWS(Orders[Amount])-1,2)", "A1:B11")]
    [InlineData("S!$A$1:INDEX(S!$B:$B,MAX(ROW(Orders[Month])))", "A1:B11")]
    [InlineData("INDIRECT(\"Orders[Amount]\")", "B2:B11")]
    [InlineData("INDIRECT(\"Orders\")", "A2:C11")]
    [InlineData("INDIRECT(\"S!Orders\")", "")]
    [InlineData("Bare[Column2]", "F1:F4")]
    [InlineData("Bare[#All]", "E1:F4")]
    [InlineData("Bare[#Headers]", "")]
    [InlineData("Bare[[#Totals],[Column1]]", "")]
    [InlineData("Orders[Nobody]", "")]
    [InlineData("Nobody[Amount]", "")]
    [InlineData("Orders[@Amount]", "")]
    [InlineData("Orders[Amount", "")]
    [InlineData("Orders[[Amount]", "")]
    [InlineData("Orders[Net ']", "")]
    public void A_part_of_a_table_is_the_cells_it_stands_for(string formula, string area)
    {
        WorkbookModel workbook = WithTables(Workbook("Global"));

        new PrintAreaFormula(workbook).AreasOf(formula, workbook.Sheets[0]).Select(static one => A1Text.Range(one.Range))
            .ShouldBe(area.Length == 0 ? [] : [area]);
    }

    /// <summary>
    /// An area of another sheet is an area, and it says which sheet it is on: that such a name is no print area is for
    /// FS-03 §4.1 to say, as it is for one that is written out.
    /// </summary>
    [Fact]
    public void An_area_of_another_sheet_keeps_the_name_of_that_sheet() =>
        AreasOf("OFFSET(S!$A$1,0,0,4,2),OFFSET(T!$A$1,0,0,7,2)").ShouldBe(["S!A1:B4", "T!A1:B7"]);

    /// <summary>A formula in a cell whose result the file does not hold has one in Excel, so nothing is said that rests on it.</summary>
    [Theory]
    [InlineData("SUM(S!$J$8:$J$9)")]
    [InlineData("COUNT(S!$J$8:$J$9)")]
    [InlineData("S!$J$8")]
    [InlineData("MATCH(3,S!$J$8:$J$9,0)")]
    public void A_cell_without_its_result_is_not_taken_for_empty(string height) =>
        AreasOf(RowsOf(height)).ShouldBeEmpty();

    [Fact]
    public void Names_that_call_themselves_come_to_an_end()
    {
        WorkbookModel workbook = Workbook("Itself");
        var watch = Stopwatch.StartNew();

        new PrintAreaFormula(workbook).AreasOf("OFFSET(S!$A$1,0,0,Itself,2)", workbook.Sheets[0]).ShouldBeEmpty();

        // Two calls in each of 64 calls would be 2 to the 64th without the allowance.
        new PrintAreaFormula(workbook).AreasOf("OFFSET(S!$A$1,0,0,Twice,2)", workbook.Sheets[0]).ShouldBeEmpty();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(60));
    }

    /// <summary>The allowance is one for all the names of the workbook, and what is behind it is not told.</summary>
    [Fact]
    public void The_names_of_a_workbook_share_one_allowance()
    {
        WorkbookModel workbook = Workbook("Global");
        var formulas = new PrintAreaFormula(workbook, steps: 100);
        const string Counted = "OFFSET(S!$A$1,0,0,COUNTA(S!$A:$A),2)";

        formulas.AreasOf(Counted, workbook.Sheets[0]).ShouldNotBeEmpty();

        // A step for each of the 40 rows and 40 cells: a second time they are not there.
        formulas.AreasOf(Counted, workbook.Sheets[0]).ShouldBeEmpty();
        formulas.AreasOf("S!$A$1:$B$2", workbook.Sheets[0]).ShouldBeEmpty();
    }

    [Fact]
    public void A_formula_as_deep_and_as_long_as_Excel_allows_none_is_not_read()
    {
        AreasOf(Nested(60)).ShouldBe(["S!A1:B4"]);
        AreasOf(Nested(65)).ShouldBeEmpty();
        AreasOf(Nested(4_000)).ShouldBeEmpty();
        AreasOf("OFFSET(S!$A$1,0,0,4" + new string(' ', 8_000) + ",2)").ShouldBe(["S!A1:B4"]);
        AreasOf("OFFSET(S!$A$1,0,0,4" + new string(' ', 8_192) + ",2)").ShouldBeEmpty();

        static string Nested(int depth) => new string('(', depth) + "OFFSET(S!$A$1,0,0,4,2)" + new string(')', depth);
    }

    /// <summary>The report says that the name is used, and nothing is owed to anyone.</summary>
    [Fact]
    public void A_print_area_that_can_be_told_is_reported_as_used()
    {
        (WorkbookModel workbook, CompatibilityReport report) = Read("OFFSET(S!$A$1,0,0,COUNTA(S!$G:$G),2)");

        DefinedName area = workbook.DefinedNames.Single(static name => name.Name == DefinedName.PrintArea);
        area.Text.ShouldBe("OFFSET(S!$A$1,0,0,COUNTA(S!$G:$G),2)");
        area.Areas.ShouldHaveSingleItem().Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(5, 2)));
        report.Warnings.ShouldNotContain(static warning => warning.Code == ParseWarnings.DefinedNameNotReferenceUnion);
        FeatureEntry entry = report.Features.Single(static one => one.Id == Features.F_PARSE_DefinedNames && one.Status == FeatureStatus.Rendered);
        entry.Locations.ShouldContain(static location => location.Sheet == "S" && location.ObjectId == DefinedName.PrintArea);
        report.Features.ShouldNotContain(static one => one.Id == Features.F_PARSE_DefinedNames && one.Status == FeatureStatus.Unsupported);
    }

    [Fact]
    public void A_print_area_that_cannot_be_told_is_reported_as_not_used()
    {
        (WorkbookModel workbook, CompatibilityReport report) = Read("OFFSET(S!$A$1,0,0,SUBTOTAL(3,S!$A:$A),2)");

        workbook.DefinedNames.Single(static name => name.Name == DefinedName.PrintArea).Areas.ShouldBeEmpty();
        report.Warnings.Where(static warning => warning.Code == ParseWarnings.DefinedNameNotReferenceUnion).ShouldHaveSingleItem();
        FeatureEntry entry = report.Features.Single(static one => one.Id == Features.F_PARSE_DefinedNames && one.Status == FeatureStatus.Unsupported);
        entry.Locations.ShouldHaveSingleItem().Sheet.ShouldBe("S");
        report.Result.ExitCode.ShouldBe(2);
    }

    /// <summary>The numbers of a formula have a point, and its text no language, whatever the user's is.</summary>
    [Fact]
    public void The_language_of_the_computer_changes_nothing()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            AreasOf("index(S!$A$1:$C$20,1.5*2,2):S!$A$1").ShouldBe(["S!A1:B3"]);
            AreasOf("offset(S!$A$1,0,0,min(S!$F$1:$F$4),2)").ShouldBe(["S!A1:B2"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static string RowsOf(string height) => "OFFSET(S!$A$1,0,0," + height + ",2)";

    private static List<string> AreasOf(string formula)
    {
        WorkbookModel workbook = Workbook("Global");
        return [.. new PrintAreaFormula(workbook).AreasOf(formula, workbook.Sheets[0]).Select(static area => area.Sheet + "!" + A1Text.Range(area.Range))];
    }

    internal static WorkbookModel Workbook(string area) => Read(area).Workbook;

    internal static WorkbookModel WithTables(WorkbookModel workbook)
    {
        var orders = new SheetTable("Orders", new CellRange(new CellRef(1, 1), new CellRef(12, 3)), HeaderRow: true, TotalRow: true, Style: null)
        {
            Columns = ["Month", "Amount", "Net #"],
        };
        var bare = new SheetTable("Bare", new CellRange(new CellRef(1, 5), new CellRef(4, 6)), HeaderRow: false, TotalRow: false, Style: null)
        {
            Columns = ["Column1", "Column2"],
        };
        return workbook with { Sheets = [workbook.Sheets[0] with { Tables = [orders, bare] }, .. workbook.Sheets.Skip(1)] };
    }

    private static (WorkbookModel Workbook, CompatibilityReport Report) Read(string area)
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        byte[] container = Package(area);
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(IntakeMessages.Messages);
        WorkbookIntake intake = WorkbookIntakeReader.Read(package, OpcPartGraph.Build(package, governor, report), governor, report);
        WorkbookModel workbook = WorkbookReader.WithPrintAreas(intake.Workbook, new NamedCells(intake.Workbook), report);
        return (workbook, report.Build(GuardedRun.Envelope(container, TerminalCondition.None) with { Mode = ReportMode.Diagnose }));
    }

    private static byte[] Package(string area)
    {
        const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var names = new StringBuilder();
        foreach ((string name, int? sheet, string text) in OtherNames.Prepend((DefinedName.PrintArea, 0, area)))
        {
            names.Append(CultureInfo.InvariantCulture, $"<definedName name=\"{name}\"");
            if (sheet is { } own)
            {
                names.Append(CultureInfo.InvariantCulture, $" localSheetId=\"{own}\"");
            }

            names.Append('>').Append(SecurityElement.Escape(text)).Append("</definedName>");
        }

        return TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/worksheets/sheet2.xml", TestPackage.WorksheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", $"""<workbook xmlns="{Spreadsheet}" xmlns:r="{Relationships}"><sheets><sheet name="S" sheetId="1" r:id="rId1"/><sheet name="T" sheetId="2" r:id="rId2"/></sheets><definedNames>{names}</definedNames></workbook>"""),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"))),
            ("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="{Spreadsheet}"><sheetData>{Rows()}</sheetData></worksheet>"""),
            ("xl/worksheets/sheet2.xml", $"""<worksheet xmlns="{Spreadsheet}"><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData></worksheet>"""));
    }

    private static string Rows()
    {
        int[] falling = [90, 70, 70, 50, 30, 10, 0];
        int[] mixed = [5, 9, 2, 7, 1, 3];
        string?[] texts = ["Name", "apple", "Pear", null, "fig", "plum"];
        int[] rising = [-90, -70, -70, -50, -50, -10, 0];
        string[] kinds =
        [
            """<c r="H1"><v>7</v></c>""",
            """<c r="H2" t="inlineStr"><is><t>7</t></is></c>""",
            """<c r="H3" t="b"><v>1</v></c>""",
            """<c r="H4" t="e"><v>#N/A</v></c>""",
            """<c r="H5" t="str"><f>""</f><v></v></c>""",
            """<c r="H6"><v>2.9</v></c>""",
        ];
        var rows = new StringBuilder();
        for (int row = 1; row <= 40; row++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">");
            Number('A', row * 10);
            Number('B', (row * 10) + 1);
            Number('C', (row * 10) + 2);
            if (row <= falling.Length)
            {
                Number('E', falling[row - 1]);
            }
            else if (row <= 10)
            {
                Text('E', row == 10 ? "end" : string.Empty);
            }

            if (row <= mixed.Length)
            {
                Number('F', mixed[row - 1]);
                if (texts[row - 1] is { } text)
                {
                    Text('G', text);
                }

                rows.Append(kinds[row - 1]);
            }

            if (row <= rising.Length)
            {
                Number('I', rising[row - 1]);
            }

            if (row == 8)
            {
                rows.Append("""<c r="J8"><f>1+2</f></c>""");
            }

            rows.Append("</row>");

            void Number(char column, int value) => rows.Append(CultureInfo.InvariantCulture, $"<c r=\"{column}{row}\"><v>{value}</v></c>");
            void Text(char column, string value) => rows.Append(CultureInfo.InvariantCulture, $"<c r=\"{column}{row}\" t=\"inlineStr\"><is><t>{value}</t></is></c>");
        }

        return rows.ToString();
    }
}
