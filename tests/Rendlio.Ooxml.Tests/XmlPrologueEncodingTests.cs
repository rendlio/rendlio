using System.Text;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §1.4's encoding clause read byte-for-byte: "Encodings honoured: UTF-8 (with or without
/// BOM) and UTF-16; any other declared encoding → W1004, exit 3."
/// </summary>
/// <remarks>
/// <para>The "with or without BOM" half is what these tests exist for.
/// <see cref="XmlPrologue.ReadDeclaredEncoding"/> scans the part's bytes rather than asking an
/// <see cref="System.Xml.XmlReader"/>, so it has to strip or decode the byte-order mark itself
/// before the declaration is legible. A part opening with a BOM the scanner does not know reads
/// as one with <em>no</em> declaration — and an absent declaration is honoured, XML's default
/// being UTF-8. So a lost BOM branch does not fail loudly: it silently accepts a
/// <c>windows-1252</c> part that §1.4 requires be refused.</para>
/// <para>Each case is therefore asserted in the direction that can actually break: a part that
/// carries the BOM <em>and</em> declares an unhonoured encoding must still be W1004. The
/// honoured direction is asserted too, but it passes either way and proves nothing on its
/// own.</para>
/// </remarks>
public sealed class XmlPrologueEncodingTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Unhonoured = "windows-1252";

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>The four byte-order-mark spellings §1.4's two encodings can arrive with.</summary>
    /// <remarks>
    /// UTF-16 has no BOM-less spelling in XML that a scanner may guess at, but a part can still
    /// be written that way, and .NET's <see cref="Encoding.Unicode"/> emits no mark unless asked
    /// — so all four combinations reach the scanner in practice.
    /// </remarks>
    public static TheoryData<string> Prologues => new()
    {
        "utf-8 with BOM",
        "utf-16 LE with BOM",
        "utf-16 BE with BOM",
        "utf-16 LE without BOM",
        "utf-16 BE without BOM",
    };

    [Theory]
    [MemberData(nameof(Prologues))]
    public void An_unhonoured_encoding_is_refused_whatever_the_byte_order_mark(string prologue)
    {
        // The load-bearing direction. Every one of these parts declares windows-1252, so every
        // one must be W1004 — which can only happen if the scanner got far enough through the
        // leading bytes to read the declaration at all.
        Outcome outcome = Read(Encode(prologue, Unhonoured));

        InvalidContainerException fault = outcome.Fault.ShouldBeOfType<InvalidContainerException>(prologue);
        fault.Fault.Code.ShouldBe(ParseWarnings.MalformedRequiredPart, prologue);
        fault.Fault.Terminal.ShouldBe(TerminalCondition.InvalidInput, prologue);
        fault.Fault.ExitCode.ShouldBe(3, prologue);
        fault.Fault.Format(ParseWarnings.Messages).ShouldContain(Unhonoured, customMessage: prologue);
    }

    [Theory]
    [MemberData(nameof(Prologues))]
    public void An_honoured_encoding_reads_whatever_the_byte_order_mark(string prologue)
    {
        // §1.4 names UTF-8 and UTF-16 as honoured, and the mark is not part of the name: the
        // same declaration must read whether the part carries one or not.
        string declared = prologue.StartsWith("utf-16", StringComparison.Ordinal) ? "utf-16" : "utf-8";
        Outcome outcome = Read(Encode(prologue, declared));

        outcome.Fault.ShouldBeNull(prologue);
        outcome.Warnings.ShouldBeEmpty(prologue);
        outcome.Root.ShouldBe("workbook", prologue);
    }

    [Fact]
    public void A_utf8_byte_order_mark_alone_is_not_a_declaration()
    {
        // A BOM with no <?xml …?> after it: the scanner must report "no declaration" rather than
        // mistake the mark for one. Absent is honoured (XML defaults to UTF-8), so this reads.
        Outcome outcome = Read([.. Utf8Bom, .. Encoding.UTF8.GetBytes($"""<workbook xmlns="{Main}"/>""")]);

        outcome.Fault.ShouldBeNull();
        outcome.Warnings.ShouldBeEmpty();
        outcome.Root.ShouldBe("workbook");
    }

    [Fact]
    public void The_scanner_sees_past_a_byte_order_mark_to_the_declaration()
    {
        // The unit-level statement of the same fact, on the two spellings whose bytes a naive
        // ASCII decode cannot read at all: a UTF-8 mark prefixes the '<' with three bytes, and
        // UTF-16 interleaves every character with a NUL.
        XmlPrologue.ReadDeclaredEncoding(Stream(Encode("utf-8 with BOM", Unhonoured)))
            .ShouldBe(Unhonoured);
        XmlPrologue.ReadDeclaredEncoding(Stream(Encode("utf-16 LE with BOM", Unhonoured)))
            .ShouldBe(Unhonoured);
        XmlPrologue.ReadDeclaredEncoding(Stream(Encode("utf-16 BE with BOM", Unhonoured)))
            .ShouldBe(Unhonoured);
        XmlPrologue.ReadDeclaredEncoding(Stream(Encode("utf-16 LE without BOM", Unhonoured)))
            .ShouldBe(Unhonoured);
        XmlPrologue.ReadDeclaredEncoding(Stream(Encode("utf-16 BE without BOM", Unhonoured)))
            .ShouldBe(Unhonoured);
    }

    [Fact]
    public void The_scanner_leaves_the_stream_where_it_found_it()
    {
        // Documented on ReadDeclaredEncoding and load-bearing: PartReader hands the same stream
        // to XmlReader immediately afterwards, so a scanner that consumed the prolog would make
        // every part unreadable.
        using MemoryStream stream = Stream(Encode("utf-8 with BOM", "utf-8"));
        stream.Position = 0;

        XmlPrologue.ReadDeclaredEncoding(stream).ShouldBe("utf-8");

        stream.Position.ShouldBe(0);
    }

    [Fact]
    public void A_declaration_beyond_the_scan_window_is_not_found()
    {
        // The scan is bounded (ScanLength), which is the point: an unbounded search over an
        // attacker-supplied part is the kind of work FS-12 exists to cap. XML permits only
        // whitespace before the declaration, so padding it past the window is malformed input —
        // the scanner reports no declaration and the reader refuses the part on its own terms.
        byte[] padded =
        [
            .. Encoding.UTF8.GetBytes(new string(' ', XmlPrologue.ScanLength)),
            .. Encoding.UTF8.GetBytes($"""<?xml version="1.0" encoding="{Unhonoured}"?><workbook xmlns="{Main}"/>"""),
        ];

        XmlPrologue.ReadDeclaredEncoding(Stream(padded)).ShouldBeNull();
    }

    /// <summary>Encodes a part declaring <paramref name="encoding"/>, in the given byte spelling.</summary>
    private static byte[] Encode(string prologue, string encoding)
    {
        string xml = $"""<?xml version="1.0" encoding="{encoding}"?><workbook xmlns="{Main}"/>""";
        return prologue switch
        {
            "utf-8 with BOM" => [.. Utf8Bom, .. Encoding.UTF8.GetBytes(xml)],
            "utf-16 LE with BOM" => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)],
            "utf-16 BE with BOM" =>
                [.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes(xml)],
            "utf-16 LE without BOM" => Encoding.Unicode.GetBytes(xml),
            "utf-16 BE without BOM" => Encoding.BigEndianUnicode.GetBytes(xml),
            _ => throw new ArgumentOutOfRangeException(nameof(prologue), prologue, "Unknown prologue spelling."),
        };
    }

    private static MemoryStream Stream(byte[] bytes) => new(bytes, writable: false);

    /// <summary>What reading one part produced.</summary>
    private sealed record Outcome(
        string? Root,
        ContainerGuardException? Fault,
        IReadOnlyList<ReportWarning> Warnings);

    /// <summary>
    /// Puts <paramref name="part"/> in a package as <c>xl/workbook.xml</c> and reads it as a
    /// required part, returning the root element's local name.
    /// </summary>
    private static Outcome Read(byte[] part)
    {
        byte[] container = ZipBuilder.Build([new ZipEntrySpec("xl/workbook.xml", part)]);

        var report = new ReportBuilder(GuardedRun.Messages);
        string? root = null;
        ContainerGuardException? fault = null;

        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        try
        {
            using var package = GuardedPackage.Open(stream, governor);
            root = PartReader.Read(
                package,
                governor,
                report,
                package.Parts[0],
                PartRequirement.Required,
                static reader =>
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == System.Xml.XmlNodeType.Element)
                        {
                            return reader.LocalName;
                        }
                    }

                    return string.Empty;
                });
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
        }

        return new Outcome(root, fault, GraphRun.Seal(report).Warnings);
    }
}
