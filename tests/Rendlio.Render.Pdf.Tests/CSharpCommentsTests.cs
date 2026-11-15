namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Pins each shape <see cref="CSharpComments.Strip"/> claims to tell apart, so the sweeps built on
/// it are statements about code and not about whichever remark happened to avoid a spelling.
/// </summary>
public class CSharpCommentsTests
{
    [Fact]
    public void A_line_comment_goes_and_the_code_before_it_stays()
    {
        string code = CSharpComments.Strip("int a = 1; // PdfSharp.Pdf is not used here\nint b = 2;\n");

        Assert.Equal("int a = 1; \nint b = 2;\n", code);
        Assert.DoesNotContain("PdfSharp.", code, StringComparison.Ordinal);
    }

    [Fact]
    public void A_doc_comment_naming_a_type_goes()
    {
        string code = CSharpComments.Strip("/// <summary>Reads what <c>PdfSharp.Pdf.PdfDocument</c> saved.</summary>\nclass PdfBytes { }\n");

        Assert.Equal("\nclass PdfBytes { }\n", code);
    }

    [Fact]
    public void A_block_comment_goes_across_lines()
    {
        string code = CSharpComments.Strip("a(); /* File.Open\n   never here */ b();\n");

        Assert.Equal("a();  b();\n", code);
    }

    [Fact]
    public void A_comment_marker_inside_a_string_literal_is_not_a_comment()
    {
        const string Source = "var ns = \"http://ns.adobe.com/xap/1.0/\"; var s = \"/* kept */\"; // gone\n";

        Assert.Equal("var ns = \"http://ns.adobe.com/xap/1.0/\"; var s = \"/* kept */\"; \n", CSharpComments.Strip(Source));
    }

    [Fact]
    public void A_verbatim_string_with_a_doubled_quote_stays_whole()
    {
        const string Source = "var p = @\"C:\\x\\\"\"y\"; // gone\n";

        Assert.Equal("var p = @\"C:\\x\\\"\"y\"; \n", CSharpComments.Strip(Source));
    }

    [Fact]
    public void A_raw_string_literal_stays_whole()
    {
        const string Source = "var r = \"\"\"\n    // not a comment\n    \"quoted\"\n    \"\"\"; // gone\n";

        Assert.Equal("var r = \"\"\"\n    // not a comment\n    \"quoted\"\n    \"\"\"; \n", CSharpComments.Strip(Source));
    }

    [Fact]
    public void A_character_literal_holding_a_quote_or_a_slash_opens_nothing()
    {
        const string Source = "if (c == '\"' || c == '/' || c == '\\'') { } // gone\n";

        Assert.Equal("if (c == '\"' || c == '/' || c == '\\'') { } \n", CSharpComments.Strip(Source));
    }

    [Fact]
    public void An_escaped_quote_in_a_regular_string_does_not_end_it()
    {
        const string Source = "var s = \"a \\\" // b\"; // gone\n";

        Assert.Equal("var s = \"a \\\" // b\"; \n", CSharpComments.Strip(Source));
    }

    [Fact]
    public void Code_without_a_comment_comes_back_unchanged()
    {
        // The identity case, so a stripper that ate a using directive would be caught by the one
        // shape the containment rule actually keys on.
        const string Source = "using PdfSharp.Pdf;\n\nnamespace X;\n\ninternal sealed class Y { private readonly PdfDocument document = new(); }\n";

        Assert.Equal(Source, CSharpComments.Strip(Source));
    }
}
