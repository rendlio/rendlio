using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <c>spec/fixtures/REC/format-eval-rules</c>: 701 formula rules, each compared cell by cell with
/// what desktop Excel paints. A rule paints exactly Excel's cells, or it is refused and the report
/// says why. A rule that paints other cells is the one thing that may never happen.
/// </summary>
/// <remarks>
/// <c>rules.tsv</c> holds the rules and Excel's answer, read off the screen colour of every cell by
/// <c>tools/oracle-probe/fs11-format-eval-rules.ps1</c>.
/// </remarks>
public sealed class FormatEvalRulesTests
{
    private const string Fixture = "format-eval-rules";

    /// <summary>
    /// The rules this build refuses, with the words of the refusal. A rule that joins this list is a
    /// loss and one that leaves it a gain; neither happens unnoticed.
    /// </summary>
    private static readonly Dictionary<string, string> Refused = new(StringComparer.Ordinal)
    {
        ["SUM(N(+$A$1:$A$3))=ROW()-1"] =
            "function N is outside the formatting profile",
        ["SUMPRODUCT(N(+$A$1:$A$3))=ROW()-1"] =
            "function N is outside the formatting profile",
        ["N(+$A$1:$A$3)=ROW()-1"] =
            "function N is outside the formatting profile",
        ["SUM(VLOOKUP($A$1:$A$3,$A$1:$B$12,2,FALSE))=ROW()-1"] =
            "function VLOOKUP with several cells as argument 1 is outside the formatting profile",
        ["SUMPRODUCT(VLOOKUP($A$1:$A$3,$A$1:$B$12,2,FALSE))=ROW()-1"] =
            "function VLOOKUP with several cells as argument 1 is outside the formatting profile",
        ["VLOOKUP($A$1:$A$3,$A$1:$B$12,2,FALSE)=ROW()-1"] =
            "function VLOOKUP with several cells as argument 1 is outside the formatting profile",
        ["SUM(LOOKUP($A$1:$A$3,$A$1:$B$12))=ROW()-1"] =
            "reading a result of unknown size cell by cell is outside the formatting profile",
        ["SUMPRODUCT(LOOKUP($A$1:$A$3,$A$1:$B$12))=ROW()-1"] =
            "reading a result of unknown size cell by cell is outside the formatting profile",
        ["LOOKUP($A$1:$A$3,$A$1:$B$12)=ROW()-1"] =
            "reading a result of unknown size cell by cell is outside the formatting profile",
        ["SUM(EDATE($C$1:$C$3,0)-46000)=ROW()-1"] =
            "function EDATE with several cells as argument 1 is outside the formatting profile",
        ["SUMPRODUCT(EDATE($C$1:$C$3,0)-46000)=ROW()-1"] =
            "function EDATE with several cells as argument 1 is outside the formatting profile",
        ["EDATE($C$1:$C$3,0)-46000=ROW()-1"] =
            "function EDATE with several cells as argument 1 is outside the formatting profile",
        ["TEXT($C1,\"mmm yyyy\")=\"Dec 2025\""] =
            "function TEXT with \"mmm yyyy\" as argument 2 is outside the formatting profile",
        ["TEXT($A1/8,\"0.0%\")=\"62.5%\""] =
            "function TEXT with \"0.0%\" as argument 2 is outside the formatting profile",
        ["noSheet=ROW()"] =
            "defined name 'noSheet' could not be evaluated",
        ["noSheet=ROW()*100"] =
            "defined name 'noSheet' could not be evaluated",
        ["SUM(twoAreas)=ROW()"] =
            "defined name 'twoAreas' could not be evaluated",
        ["COUNT(twoAreas)=ROW()"] =
            "defined name 'twoAreas' could not be evaluated",
        ["SUM(toIndex)=ROW()"] =
            "defined name 'toIndex' could not be evaluated",
        ["2^3^2=64"] =
            "a power of a power is outside the formatting profile",
        ["(-8)^(1/3)=-2"] =
            "a root of a negative number (Numbers!AS1) is outside the formatting profile",
        ["MOD(1000000000000000,7)>1"] =
            "the rest of a very large number (Numbers!AU1) is outside the formatting profile",
        ["ABS(INDEX($C$1:$C$12,0.5))=10"] =
            "a row or column number that turns out to be 0 (Cells!AX1) is outside the formatting profile",
        ["ISERROR(INDEX($A$1:$C$12,$A1))"] =
            "reading a result of unknown size cell by cell is outside the formatting profile",
        ["$B1+0>0"] =
            "a number that Excel may read in a text, as a date or an amount (Texts!AJ1) is outside the formatting profile",
        ["MONTH($B1)=1"] =
            "a number that Excel may read in a text, as a date or an amount (Texts!AK1) is outside the formatting profile",
        ["ISERROR($B1*1)"] =
            "a number that Excel may read in a text, as a date or an amount (Texts!AL1) is outside the formatting profile",
        ["COUNTIF($B$1:$B$12,$B1)=1"] =
            "a text beside a criterion that Excel may read in another way (Texts!AM1) is outside the formatting profile",
        ["COUNTIF($C$1:$C$12,$C1)=1"] =
            "a text beside a criterion that Excel may read in another way (Signs!AF7) is outside the formatting profile",
        ["ISERROR(COUNTIF($C$1:$C$12,$C1))"] =
            "a text beside a criterion that Excel may read in another way (Signs!AG7) is outside the formatting profile",
        ["COUNTIF($B$1:$B$12,5)=ROW()"] =
            "a text beside a criterion that Excel may read in another way (Texts!AN1) is outside the formatting profile",
    };

    [Fact]
    public void Every_rule_paints_what_Excel_paints_or_is_refused_by_name()
    {
        CfFixtureEngineTests.Run run = CfFixtureEngineTests.Of(Fixture, "REC");
        var refusals = run.Report.Warnings
            .Where(static warning => warning.Code == "W2502")
            .ToDictionary(
                static warning => warning.Location!.Sheet + "!" + warning.Location.Ref,
                static warning => warning.Message,
                StringComparer.Ordinal);

        List<string> wrong = [];
        List<string> refused = [];
        int equal = 0;
        foreach (string line in File.ReadLines(Path.Combine(
            NativeShim.RepoRoot, "spec", "fixtures", "REC", Fixture, "rules.tsv")))
        {
            string[] rule = line.Split('\t');
            (string sheet, string sqref, string formula) = (rule[0], rule[1], rule[2]);
            string where = sheet + "!" + sqref.Split(' ')[0];

            if (refusals.TryGetValue(where, out string? why))
            {
                refused.Add(formula);
                if (!Refused.TryGetValue(formula, out string? expected)
                    || !why.Contains("(" + expected + ")", StringComparison.Ordinal))
                {
                    wrong.Add($"{where} {formula}: {why}");
                }

                continue;
            }

            string[] excel = rule[3] == "-" ? [] : rule[3].Split(' ');
            HashSet<string> own = [.. Cells(sqref)];
            string[] ours = [.. run.Painted[sheet].Where(own.Contains)];
            if (excel.ToHashSet(StringComparer.Ordinal).SetEquals(ours))
            {
                equal++;
                continue;
            }

            wrong.Add($"{where} {formula}: Excel paints [{rule[3]}], this build [{string.Join(' ', ours)}]");
        }

        string.Join("\n", wrong).ShouldBeEmpty();
        refused.Distinct(StringComparer.Ordinal).ShouldBe(Refused.Keys, ignoreOrder: true);

        // The control: every rule of the workbook was compared.
        (equal + refused.Count).ShouldBe(701);
    }

    /// <summary>
    /// A server converts several workbooks at once. What the library could not answer it notes by the
    /// thread that asked and takes back before the call ends; a note that reached another conversion
    /// would refuse a rule there or lose a refusal here, and nothing would say so.
    /// </summary>
    [Fact]
    public async Task Workbooks_converted_side_by_side_get_the_answers_each_gets_alone()
    {
        string alone = Said();
        alone.ShouldContain("a text beside a criterion", Case.Sensitive, "some rules are refused by their values");

        string[] together = await Task.WhenAll(Enumerable.Range(0, 8).Select(static _ => Task.Run(Said)));

        together.Count(said => said == alone).ShouldBe(together.Length);
    }

    /// <summary>Neither what a rule paints nor why one is refused follows the computer's settings.</summary>
    [Fact]
    public void The_answers_are_the_same_where_a_comma_is_the_decimal_point() =>
        NativeShim.WhereACommaIsTheDecimalPoint(Said).ShouldBe(Said());

    /// <summary>Every cell the rules paint and every refusal, as one text.</summary>
    private static string Said()
    {
        CfFixtureEngineTests.Run run = CfFixtureEngineTests.Of(Fixture, "REC");
        return string.Join(
            '\n',
            run.Painted.Select(static sheet => sheet.Key + ": " + string.Join(' ', sheet.Value))
                .Concat(run.Report.Warnings.Select(static warning =>
                    warning.Location?.Sheet + "!" + warning.Location?.Ref + " " + warning.Message)));
    }

    /// <summary>The cells of a rule's <c>@sqref</c>.</summary>
    private static IEnumerable<string> Cells(string sqref)
    {
        foreach (string area in sqref.Split(' '))
        {
            string[] corners = area.Split(':');
            (CellRef from, CellRef to) = (At(corners[0]), At(corners[^1]));
            for (int row = from.Row1; row <= to.Row1; row++)
            {
                for (int column = from.Col1; column <= to.Col1; column++)
                {
                    yield return new CellRef(row, column).ToA1();
                }
            }
        }

        static CellRef At(string address)
        {
            string letters = address.TrimEnd("0123456789".ToCharArray());
            return new CellRef(
                int.Parse(address.AsSpan(letters.Length), CultureInfo.InvariantCulture),
                letters.Aggregate(0, static (column, letter) => (column * 26) + letter - 'A' + 1));
        }
    }
}
