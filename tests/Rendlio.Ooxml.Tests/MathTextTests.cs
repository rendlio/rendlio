using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>FS-19 §7.3: a formula in the text of a shape, read as one line of runs.</summary>
public sealed class MathTextTests
{
    private const string N = "<m:r><m:t>n</m:t></m:r>";
    private const string Sum = "<m:r><m:t>n+1</m:t></m:r>";
    private const string Word = "<m:r><m:t>ab</m:t></m:r>";
    private const string Half = "<m:f><m:num><m:r><m:t>1</m:t></m:r></m:num><m:den><m:r><m:t>2</m:t></m:r></m:den></m:f>";
    private const string Power = $"<m:sSup><m:e>{N}</m:e><m:sup>{N}</m:sup></m:sSup>";

    /// <summary>Each construct with its parts: <c>^</c> and <c>_</c> stand here for a raised and a lowered run.</summary>
    [Theory]
    [InlineData(N, "n")]
    [InlineData($"<m:f><m:fPr><m:type m:val=\"bar\"/></m:fPr><m:num>{N}</m:num><m:den>{Sum}</m:den></m:f>", "n/(n+1)")]
    [InlineData($"<m:f><m:num>{Sum}</m:num><m:den><m:r><m:t>2.5</m:t></m:r></m:den></m:f>", "(n+1)/2.5")]
    [InlineData($"<m:f><m:num>{N}{N}</m:num><m:den><m:d><m:e>{Sum}</m:e></m:d></m:den></m:f>", "(nn)/(n+1)")]
    [InlineData($"<m:sSup><m:e>{N}</m:e><m:sup>{Sum}</m:sup></m:sSup>", "n^n+1")]
    [InlineData($"<m:sSubSup><m:e>{N}</m:e><m:sub>{N}</m:sub><m:sup>{Sum}</m:sup></m:sSubSup>", "n_n^n+1")]
    [InlineData($"<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e>{Sum}</m:e></m:rad>", "√(n+1)")]
    [InlineData($"<m:rad><m:deg>{N}</m:deg><m:e>{N}</m:e></m:rad>", "^n√n")]
    [InlineData($"<m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr><m:sub>{N}</m:sub><m:sup>{N}</m:sup><m:e>{Sum}</m:e></m:nary>", "∑_n^nn+1")]
    [InlineData($"<m:nary><m:sub>{N}</m:sub><m:sup/><m:e>{N}</m:e></m:nary>", "∫_nn")]
    [InlineData($"<m:d><m:dPr><m:begChr m:val=\"[\"/><m:sepChr m:val=\",\"/><m:endChr m:val=\"\"/></m:dPr><m:e>{N}</m:e><m:e>{N}</m:e></m:d>", "[n,n")]
    [InlineData($"<m:func><m:fName><m:r><m:t>sin</m:t></m:r></m:fName><m:e>{N}</m:e></m:func>", "sin n")]
    [InlineData($"<m:limLow><m:e>{N}</m:e><m:lim>{N}</m:lim></m:limLow>", "n_n")]
    [InlineData($"<m:m><m:mr><m:e>{N}</m:e><m:e>{N}</m:e></m:mr><m:mr><m:e>{N}</m:e></m:mr></m:m>", "n n; n")]
    [InlineData("<m:eqArr><m:e><m:r><m:t>a&amp;=b</m:t></m:r></m:e><m:e><m:r><m:t>&amp;=c</m:t></m:r></m:e></m:eqArr>", "a=b; =c")]
    [InlineData($"<m:limUpp><m:e>{N}</m:e><m:lim>{N}</m:lim></m:limUpp>", "n^n")]

    // Excel prints what is there, also where the formula says that it is hidden, but for a phantom.
    [InlineData($"<m:nary><m:naryPr><m:subHide m:val=\"1\"/></m:naryPr><m:sub>{N}</m:sub><m:e>{N}</m:e></m:nary>", "∫_nn")]
    [InlineData($"<m:phant><m:e>{N}</m:e></m:phant>", "n")]
    [InlineData($"<m:phant><m:phantPr><m:show m:val=\"1\"/></m:phantPr><m:e>{N}</m:e></m:phant>", "n")]
    [InlineData($"<m:phant><m:phantPr><m:show m:val=\"0\"/></m:phantPr><m:e>{Sum}</m:e></m:phant>", "")]

    // Two rows without a bar between them are not a quotient.
    [InlineData($"<m:d><m:e><m:f><m:fPr><m:type m:val=\"noBar\"/></m:fPr><m:num>{N}</m:num><m:den>{Sum}</m:den></m:f></m:e></m:d>", "(n; n+1)")]

    // A fraction or a root beside a letter or a number would run into it.
    [InlineData($"<m:r><m:t>2</m:t></m:r>{Half}", "2(1/2)")]
    [InlineData($"<m:r><m:t>=</m:t></m:r>{Half}<m:r><m:t>+n</m:t></m:r>", "=1/2+n")]
    [InlineData($"{Half}{N}", "(1/2)n")]
    [InlineData($"{Half}{Half}", "(1/2)(1/2)")]
    [InlineData($"<m:rad><m:e>{N}</m:e></m:rad>{N}", "(√n)n")]
    [InlineData($"<m:sSup><m:e>{Half}</m:e><m:sup>{N}</m:sup></m:sSup>", "(1/2)^n")]

    // In an exponent nothing is raised a second time.
    [InlineData($"<m:sSup><m:e>{N}</m:e><m:sup>{Power}</m:sup></m:sSup>", "n^n^^^n")]
    [InlineData($"<m:sSup><m:e>{N}</m:e><m:sup><m:sSub><m:e>{N}</m:e><m:sub>{Sum}</m:sub></m:sSub></m:sup></m:sSup>", "n^n^_^(^n+1^)")]
    [InlineData($"<m:sSup><m:e>{Power}</m:e><m:sup>{N}</m:sup></m:sSup>", "(n^n)^n")]
    [InlineData($"<m:sSup><m:e>{N}</m:e><m:sup><m:rad><m:deg>{N}</m:deg><m:e>{Sum}</m:e></m:rad></m:sup></m:sSup>", "n^(^n+1^)^^(1/^n^)")]
    [InlineData($"<m:sSup><m:e>{N}</m:e><m:sup><m:rad><m:deg/><m:e>{N}</m:e></m:rad></m:sup></m:sSup>", "n^√^n")]

    // An accent stands over one letter, and a bar over a word. An arrow no font has.
    [InlineData($"<m:acc><m:accPr><m:chr m:val=\"̃\"/></m:accPr><m:e>{N}</m:e></m:acc>", "ñ")]
    [InlineData($"<m:acc><m:e>{N}</m:e></m:acc>", "n̂")]
    [InlineData($"<m:acc><m:e>{Word}</m:e></m:acc>", "ab")]
    [InlineData($"<m:acc><m:accPr><m:chr m:val=\"⃗\"/></m:accPr><m:e>{N}</m:e></m:acc>", "n")]
    [InlineData($"<m:bar><m:e>{N}</m:e></m:bar>", "n̲")]
    [InlineData($"<m:bar><m:barPr><m:ctrlPr/></m:barPr><m:e>{N}</m:e></m:bar>", "n̲")]
    [InlineData($"<m:bar><m:barPr><m:pos m:val=\"top\"/></m:barPr><m:e>{Word}</m:e></m:bar>", "a̅b̅")]
    [InlineData($"<m:bar><m:barPr><m:pos m:val=\"top\"/></m:barPr><m:e>{Sum}</m:e></m:bar>", "n+1")]
    [InlineData($"<m:somethingNew><m:e>{Sum}</m:e></m:somethingNew>", "n+1")]
    [InlineData("<m:r/>", "")]
    [InlineData("<m:f/>", "")]
    public void Every_construct_is_written_on_one_line(string formula, string line) =>
        string.Concat(Paragraph($"<m:oMath>{formula}</m:oMath>").Runs.Cast<TextRun.Text>().Select(static run =>
        {
            run.Formula.ShouldBeTrue();
            return (run.Properties?.Baseline ?? 0) switch { > 0 => "^", < 0 => "_", _ => string.Empty } + run.Characters;
        })).ShouldBe(line);

    /// <summary>
    /// A formula in a line stands in the line; one that has the line for itself stands where it says, or in
    /// the middle.
    /// </summary>
    [Theory]
    [InlineData("<m:oMath>" + N + "</m:oMath>", "", TextAlignment.Right)]
    [InlineData("<m:oMathPara><m:oMath>" + N + "</m:oMath></m:oMathPara>", "", TextAlignment.Center)]
    [InlineData("<m:oMathPara><m:oMathParaPr><m:jc m:val=\"left\"/></m:oMathParaPr><m:oMath>" + N + "</m:oMath></m:oMathPara>", "", TextAlignment.Left)]
    [InlineData("<m:oMathPara><m:oMathParaPr><m:jc m:val=\"centerGroup\"/></m:oMathParaPr><m:oMath>" + N + "</m:oMath></m:oMathPara>", "", TextAlignment.Center)]
    [InlineData("<m:oMathPara><m:oMath>" + N + "</m:oMath></m:oMathPara>", "<a:r><a:t>text</a:t></a:r>", TextAlignment.Right)]
    public void A_formula_with_a_line_of_its_own_has_its_own_place(string formula, string before, TextAlignment alignment) =>
        Paragraph(formula, before).Properties.ShouldNotBeNull().Alignment.ShouldBe(alignment);

    /// <summary>The size and the colour are those of the run, and a sign has those of the run before it.</summary>
    [Fact]
    public void A_run_keeps_what_it_states_but_for_its_place_on_the_line()
    {
        const string Big = """<m:r><a:rPr sz="2000" i="1"/><m:t>x</m:t></m:r>""";

        TextRun.Text[] runs = [.. Paragraph($"<m:oMath><m:f><m:num>{Big}</m:num><m:den>{N}</m:den></m:f><m:sSup><m:e>{Big}</m:e><m:sup>{Big}</m:sup></m:sSup></m:oMath>")
            .Runs.Cast<TextRun.Text>()];

        runs.Select(static run => run.Characters).ShouldBe(["(", "x", "/", "n", ")", "x", "x"]);
        runs.Select(static run => run.Properties?.SizeHundredths).ShouldBe([2000, 2000, 2000, null, 2000, 2000, 2000]);
        runs[6].Properties.ShouldNotBeNull().Baseline.ShouldBe(30_000);
        runs[6].Properties.ShouldNotBeNull().Italic.ShouldBe(true);
    }

    /// <summary>
    /// The letters of Unicode's mathematical block, which hardly a font has, are the ordinary ones: the first
    /// and the last of each alphabet, and the signs between them.
    /// </summary>
    [Theory]
    [InlineData(0x1D400, 'A')]
    [InlineData(0x1D433, 'z')]
    [InlineData(0x1D44E, 'a')]
    [InlineData(0x1D465, 'x')]
    [InlineData(0x1D6A3, 'z')]
    [InlineData(0x1D6A4, 'i')]
    [InlineData(0x1D6A8, 'Α')]
    [InlineData(0x1D6B8, 'Ρ')]
    [InlineData(0x1D6B9, 'Θ')]
    [InlineData(0x1D6BA, 'Σ')]
    [InlineData(0x1D6C0, 'Ω')]
    [InlineData(0x1D6C1, '∇')]
    [InlineData(0x1D6C2, 'α')]
    [InlineData(0x1D6DA, 'ω')]
    [InlineData(0x1D6DB, '∂')]
    [InlineData(0x1D70B, 'π')]
    [InlineData(0x1D7C9, 'ϖ')]
    [InlineData(0x1D7CE, '0')]
    [InlineData(0x1D7FF, '9')]
    [InlineData(0x210E, 'h')]
    public void A_mathematical_letter_is_the_ordinary_one(int code, char plain) =>
        MathText.Plain("1" + char.ConvertFromUtf32(code) + "=").ShouldBe("1" + plain + "=");

    [Theory]
    [InlineData("a+b")]
    [InlineData("\U0001F600")]
    [InlineData("\uD835")]
    public void Any_other_text_stays(string text) => MathText.Plain(text).ShouldBe(text == "\uD835" ? "�" : text);

    private static TextParagraph Paragraph(string formula, string before = "")
    {
        WorksheetRunResult run = WorksheetRun.Build(TestPackage.WithWorksheetBody(
            """<sheetData/><drawing r:id="rId1"/>""",
            [Rel.Office("rId1", "drawing", "../drawings/drawing1.xml")],
            (
                "xl/drawings/drawing1.xml",
                $"""<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:a14="http://schemas.microsoft.com/office/drawing/2010/main" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math"><xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="100" cy="100"/><xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="T"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr/><xdr:txBody><a:bodyPr/><a:p><a:pPr algn="r"/>{before}<a14:m>{formula}</a14:m></a:p></xdr:txBody></xdr:sp><xdr:clientData/></xdr:absoluteAnchor></xdr:wsDr>""")));
        return run.Only.Sheet.Drawings.ShouldHaveSingleItem().Content.ShouldBeOfType<ShapeContent>()
            .Text.ShouldNotBeNull().Paragraphs.ShouldHaveSingleItem();
    }
}
