using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §3.2, rule by rule. Threat T1 (zip-slip) is defeated here or nowhere: this is the
/// only code that decides whether a name is allowed to name anything at all.
/// </summary>
public sealed class OpcPartNameTests
{
    [Theory]
    [InlineData("xl/workbook.xml")]
    [InlineData("[Content_Types].xml")]
    [InlineData("_rels/.rels")]
    [InlineData("xl/worksheets/_rels/sheet1.xml.rels")]
    [InlineData("xl/media/image 1.png")]
    [InlineData("a")]
    public void A_conventional_part_name_is_accepted(string name)
    {
        OpcPartName.ValidateDecoded(name).ShouldBe(PartNameRejection.None);
    }

    [Theory]
    [InlineData("../../evil.xml")]
    [InlineData("xl/../../evil.xml")]
    [InlineData("./xl/workbook.xml")]
    [InlineData("xl//workbook.xml")]
    [InlineData("/xl/workbook.xml")]
    [InlineData("xl\\workbook.xml")]
    [InlineData("..")]
    [InlineData("xl/")]
    [InlineData("")]
    public void Rule_two_refuses_traversal_and_malformed_paths(string name)
    {
        OpcPartName.ValidateDecoded(name).ShouldBe(PartNameRejection.Traversal);
    }

    [Theory]
    [InlineData("C:/evil.xml")]
    [InlineData("c:evil.xml")]
    public void Rule_three_refuses_a_drive_letter_prefix(string name)
    {
        OpcPartName.ValidateDecoded(name).ShouldBe(PartNameRejection.AbsolutePath);
    }

    [Theory]
    [InlineData("%2e%2e%2fevil.xml")]
    [InlineData("%2E%2E/evil.xml")]
    [InlineData("xl%2f%2e%2e%2f%2e%2e%2fevil.xml")]
    [InlineData("xl%5cevil.xml")]
    [InlineData("%2fetc%2fpasswd")]
    public void Rule_three_refuses_a_traversal_hidden_behind_percent_encoding(string name)
    {
        OpcPartName.ValidateDecoded(name).ShouldBe(PartNameRejection.AbsolutePath);
    }

    [Fact]
    public void Percent_encoding_that_decodes_to_something_harmless_is_still_a_part_name()
    {
        // %20 is how a space is written in an OPC part name; refusing every '%' would refuse
        // legitimate workbooks.
        OpcPartName.ValidateDecoded("xl/media/image%201.png").ShouldBe(PartNameRejection.None);
    }

    [Theory]
    [InlineData("xl/work\u0000book.xml")]
    [InlineData("xl/work\u001Fbook.xml")]
    [InlineData("xl/work\u007Fbook.xml")]
    public void Rule_one_refuses_control_characters_and_DEL(string name)
    {
        OpcPartName.ValidateDecoded(name).ShouldBe(PartNameRejection.Encoding);
    }

    [Fact]
    public void Rule_one_admits_the_characters_just_outside_the_control_range()
    {
        // U+0080..U+009F are control characters to char.IsControl but not to FS-12 §3.2, which
        // names "below U+0020 or DEL" and nothing else.
        OpcPartName.ValidateDecoded("xl/\u0080\u009F.xml").ShouldBe(PartNameRejection.None);
    }

    [Fact]
    public void Rule_four_refuses_a_name_over_1024_characters()
    {
        OpcPartName.ValidateDecoded("xl/" + new string('a', 1022)).ShouldBe(PartNameRejection.TooLong);
        OpcPartName.ValidateDecoded("xl/" + new string('a', 1021)).ShouldBe(PartNameRejection.None);
    }

    [Fact]
    public void Rule_one_refuses_bytes_that_are_not_valid_UTF8_when_the_UTF8_flag_is_set()
    {
        byte[] invalid = [(byte)'x', 0xC3, 0x28];

        OpcPartName.Validate(invalid, utf8: true, out string name).ShouldBe(PartNameRejection.Encoding);
        name.ShouldBeEmpty();
    }

    [Fact]
    public void Rule_one_refuses_non_ASCII_bytes_when_the_UTF8_flag_is_clear()
    {
        byte[] high = [(byte)'x', 0xE9];

        OpcPartName.Validate(high, utf8: false, out _).ShouldBe(PartNameRejection.Encoding);
    }

    [Fact]
    public void A_valid_UTF8_name_decodes()
    {
        byte[] raw = Encoding.UTF8.GetBytes("xl/media/Bild-ü.png");

        OpcPartName.Validate(raw, utf8: true, out string name).ShouldBe(PartNameRejection.None);
        name.ShouldBe("xl/media/Bild-ü.png");
    }

    [Fact]
    public void An_oversize_raw_name_is_refused_without_being_decoded()
    {
        byte[] raw = Encoding.UTF8.GetBytes(new string('a', OpcPartName.MaxLength + 1));

        OpcPartName.Validate(raw, utf8: true, out _).ShouldBe(PartNameRejection.TooLong);
    }

    [Fact]
    public void Part_names_compare_case_insensitively()
    {
        // OPC part-name equivalence, which is what makes SEC-duplicate-part a duplicate.
        OpcPartName.Comparer.Equals("xl/Workbook.xml", "XL/workbook.XML").ShouldBeTrue();
        OpcPartName.Comparer.Equals("xl/workbook.xml", "xl/workbook2.xml").ShouldBeFalse();
    }

    [Fact]
    public void Case_folding_stops_at_ASCII()
    {
        // Review round 1, Low: StringComparer.OrdinalIgnoreCase folds the whole Unicode range,
        // so it equated these two distinct OPC parts and a workbook holding both was refused as
        // a duplicate. FS-12 §3.2 says ASCII, so only A-Z fold.
        OpcPartName.Comparer.Equals("xl/Ä.xml", "xl/ä.xml").ShouldBeFalse();
        OpcPartName.Comparer.Equals("xl/İ.xml", "xl/i.xml").ShouldBeFalse();

        // ASCII still folds, and the hash has to agree with Equals or dictionary lookups miss.
        OpcPartName.Comparer.GetHashCode("xl/Workbook.xml")
            .ShouldBe(OpcPartName.Comparer.GetHashCode("XL/workbook.XML"));
        OpcPartName.Comparer.Equals("xl/Ä.xml", "xl/Ä.xml").ShouldBeTrue();
    }

    [Fact]
    public void Two_parts_differing_only_outside_ASCII_are_two_parts()
    {
        // The impact the comparer bug actually had, at the level a user would see it.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/Ä.xml", "<upper/>"),
            ZipEntrySpec.Text("xl/ä.xml", "<lower/>"));

        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

        package.Parts.Count.ShouldBe(2);
    }

    [Fact]
    public void Ordering_is_total_and_ASCII_folded()
    {
        // Compare has to stay consistent with Equals: equal-by-Equals must compare 0, and the
        // ordering must still be a strict order on everything else.
        OpcPartName.Comparer.Compare("xl/A.xml", "xl/a.xml").ShouldBe(0);
        OpcPartName.Comparer.Compare("xl/a.xml", "xl/b.xml").ShouldBeLessThan(0);
        OpcPartName.Comparer.Compare("xl/b.xml", "xl/a.xml").ShouldBeGreaterThan(0);
        OpcPartName.Comparer.Compare("xl/a", "xl/a.xml").ShouldBeLessThan(0);
    }
}
