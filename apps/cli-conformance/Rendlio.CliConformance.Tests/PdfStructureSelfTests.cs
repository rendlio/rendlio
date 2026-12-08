using System.Globalization;
using System.Text;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The non-vacuity proof for <see cref="PdfStructure"/>: what it accepts as a page, and what it
/// must go on refusing.
/// </summary>
/// <remarks>
/// <para>Every row of §2 that converts asserts "the document parses and has the page count the
/// report claims", and this reader is the whole of what that sentence means. Its failures are
/// therefore two-sided and both are silent: a reader that is too strict reds a lawful document for
/// a reason no FS states, and one that is too loose lets a malformed one through with every
/// converting row green. The class had neither rows nor a control until RE-1037, and had already
/// shipped one defect of exactly the first kind — it asked for the substring
/// <c>"/Type /Catalog"</c>, with the space, which no PdfSharp output has (a PDF name is
/// self-delimiting, ISO 32000-1 §7.3.5), so the engine's perfectly ordinary catalogue read as an
/// unparseable document. That was found by pointing the suite at the real binary and nothing here
/// would have found it.</para>
/// <para><b>Hand-built documents, which is the opposite of what
/// <see cref="SchemaValidatorSelfTests"/> does, and for the opposite reason.</b> A mutated report
/// proves the validator rejects one thing about a genuine document; here the question is which
/// spellings of a <em>lawful</em> document the reader admits, and the spellings that matter are the
/// ones neither binary in this suite happens to emit. A synthetic file is the only way to ask. The
/// builder below computes real xref offsets rather than faking them, so every document these rows
/// use is one the reader's other assertions accept — the <c>/Type</c> reading is all that
/// varies.</para>
/// <para>Binary-independent by construction: nothing here runs a CLI, so the rows say the same
/// thing on both legs.</para>
/// </remarks>
[Trait("Row", "selftest")]
public sealed class PdfStructureSelfTests
{
    /// <summary>
    /// The page dictionary a writer that embeds its font inline produces — the resource before the
    /// page's own <c>/Type</c>, which no rule of ISO 32000-1 forbids.
    /// </summary>
    /// <remarks>
    /// The one the reader used to get wrong: a first-match search for <c>/Type</c> lands on the
    /// font's, and the page then "declares /Type /Font". Both hazards are in this one dictionary —
    /// a nested <c>/Type</c>, and <c>/Subtype /Type1</c>, whose value begins with the key being
    /// searched for.
    /// </remarks>
    private const string InlineFontPage =
        "<< /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> "
        + "/Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>";

    [Fact]
    public void A_page_that_declares_a_resource_before_its_own_Type_is_still_a_page()
    {
        using var scratch = ScratchDirectory.ForRow("selftest-pdf-nested");

        PdfStructure.ReadAndAssertParseable(OnePage(scratch, "nested", InlineFontPage))
            .ShouldHavePageCount(1);
    }

    [Theory]
    [InlineData("spaced", "<< /Type /Page /Parent 2 0 R >>", "<< /Type /Catalog /Pages 2 0 R >>")]
    [InlineData("tight", "<</Type/Page/Parent 2 0 R>>", "<</Type/Catalog/Pages 2 0 R>>")]
    public void The_white_space_between_a_key_and_its_name_value_is_optional(
        string name,
        string page,
        string catalogue)
    {
        // The RE-1037 defect, pinned here rather than only on the real leg: the stub writes the
        // spaced spelling and PdfSharp — which the engine emits through — writes the tight one, so
        // a reader that asks for either substring literally is green against one binary and red
        // against the other for a reason the CLI contract never mentions.
        //
        // The `tight` row found a second one while it was being written: `Reference` split the
        // trailing `R>>` of `/Pages 2 0 R>>` on white space only and read the token as `R>>`, so a
        // document with no space before its closing delimiter was "not an indirect reference".
        // Same class as the `/Type` defect and the same fix `Count` already had — `>` separates.
        using var scratch = ScratchDirectory.ForRow("selftest-pdf-" + name);

        PdfStructure.ReadAndAssertParseable(OnePage(scratch, name, page, catalogue))
            .ShouldHavePageCount(1);
    }

    [Fact]
    public void A_key_that_merely_starts_with_Type_is_not_the_Type_key()
    {
        // Synthetic on purpose, and it is the reader's property being asserted rather than any
        // writer's behaviour: ISO 32000-1 lets a dictionary carry keys a consumer does not know, so
        // "the first five characters /Type" is not the same question as "the key /Type". `/Type1`
        // is the shortest real name that collides.
        using var scratch = ScratchDirectory.ForRow("selftest-pdf-prefix");

        PdfStructure.ReadAndAssertParseable(
                OnePage(scratch, "prefix", "<< /Type1 /Nonsense /Type /Page /Parent 2 0 R >>"))
            .ShouldHavePageCount(1);
    }

    [Fact]
    public void A_page_tree_node_listed_as_a_kid_is_refused()
    {
        // The control for the value half: `/Type /Pages` starts with `/Page` and is not one. The two
        // live in the same tree, and telling them apart is the whole of what the page count counts.
        using var scratch = ScratchDirectory.ForRow("selftest-pdf-pages");

        Should.Throw<ShouldAssertException>(() =>
                PdfStructure.ReadAndAssertParseable(
                        OnePage(scratch, "pages", "<< /Type /Pages /Kids [] /Count 0 >>"))
                    .ShouldHavePageCount(1))
            .Message.ShouldContain("should declare /Type /Page");
    }

    [Fact]
    public void A_dictionary_whose_only_Type_is_a_nested_one_declares_none()
    {
        // The control for the depth guard, and the reason it is read off the MESSAGE: a reader that
        // ignored depth would also refuse this document, so "it failed" proves nothing here. It has
        // to fail as "declares no /Type" — the nested font's was not borrowed.
        using var scratch = ScratchDirectory.ForRow("selftest-pdf-borrowed");

        Should.Throw<ShouldAssertException>(() =>
                PdfStructure.ReadAndAssertParseable(
                        OnePage(
                            scratch,
                            "borrowed",
                            "<< /Parent 2 0 R /Resources << /Font << /Type /Font >> >> >>"))
                    .ShouldHavePageCount(1))
            .Message.ShouldContain("declares no /Type");
    }

    /// <summary>
    /// Writes a one-page document whose single page carries <paramref name="page"/>.
    /// </summary>
    /// <param name="scratch">Where it is written.</param>
    /// <param name="name">The file name stem, so concurrent rows do not share a path.</param>
    /// <param name="page">The page object's dictionary, delimiters included.</param>
    /// <param name="catalogue">The catalogue's dictionary; the spaced spelling by default.</param>
    /// <returns>The absolute path.</returns>
    private static string OnePage(
        ScratchDirectory scratch,
        string name,
        string page,
        string catalogue = "<< /Type /Catalog /Pages 2 0 R >>")
    {
        string path = scratch.File(name + ".pdf");
        File.WriteAllBytes(path, Build(catalogue, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", page));
        return path;
    }

    /// <summary>
    /// Assembles a PDF from its objects, numbered from 1, with a cross-reference table whose
    /// offsets are measured rather than asserted.
    /// </summary>
    /// <remarks>
    /// The same layout <c>apps/stub-cli/Program.cs</c> writes, which is what makes these documents
    /// answerable by the rest of the reader: an offset that does not land on <c>N 0 obj</c> is the
    /// one thing it refuses before it reads any dictionary at all.
    /// </remarks>
    /// <param name="objects">The object bodies, in order.</param>
    /// <returns>The file's bytes.</returns>
    private static byte[] Build(params string[] objects)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();

        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(text.Length);
            text.Append(Number(index + 1)).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }

        int xref = text.Length;
        text.Append("xref\n0 ").Append(Number(objects.Length + 1)).Append("\n0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            text.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        text.Append("trailer\n<< /Size ").Append(Number(objects.Length + 1))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(Number(xref)).Append("\n%%EOF\n");

        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>A PDF integer: invariant digits, because the file format has no other kind.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its decimal text.</returns>
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
