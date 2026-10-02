using System.Text;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §1.4 — what happens when a part will not parse, and the declared-encoding rule. The
/// classification itself (which parts are required) is asserted here at the level that decides
/// it, independently of which parts the graph happens to read.
/// </summary>
public sealed class PartReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Malformed = "<theme><clrScheme></theme>";

    public static TheoryData<PartRequirement, bool> Requirements => new()
    {
        { PartRequirement.Required, true },
        { PartRequirement.RequiredWhenReferenced, true },
        { PartRequirement.Optional, false },
    };

    public static TheoryData<string> HonouredEncodings => new()
    {
        "utf-8",
        "UTF-8",
        "Utf-8",
        "utf-16",
        "UTF-16",
    };

    public static TheoryData<string> UnhonouredEncodings => new()
    {
        "windows-1252",
        "iso-8859-1",
        "us-ascii",
        "utf-32",
        "shift_jis",
    };

    [Theory]
    [MemberData(nameof(Requirements))]
    public void IsFatal_matches_the_section_1_4_split(PartRequirement requirement, bool fatal)
    {
        PartReader.IsFatal(requirement).ShouldBe(fatal);
    }

    [Fact]
    public void A_malformed_optional_part_is_W1005_and_the_read_returns_nothing()
    {
        Outcome outcome = Read(Malformed, PartRequirement.Optional);

        outcome.Fault.ShouldBeNull();
        outcome.Value.ShouldBeNull();

        ReportWarning warning = outcome.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.MalformedOptionalPart);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Malformed XML in optional part xl/part.xml; part skipped.");
    }

    [Theory]
    [MemberData(nameof(Requirements))]
    public void A_malformed_required_part_is_W1004_at_exit_3(PartRequirement requirement, bool fatal)
    {
        Outcome outcome = Read(Malformed, requirement);

        if (!fatal)
        {
            outcome.Fault.ShouldBeNull();
            return;
        }

        InvalidContainerException fault = outcome.Fault.ShouldBeOfType<InvalidContainerException>();
        fault.Fault.Code.ShouldBe(ParseWarnings.MalformedRequiredPart);
        fault.Fault.Terminal.ShouldBe(TerminalCondition.InvalidInput);
        fault.Fault.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void The_W1004_detail_is_a_position_and_never_the_parsers_own_words()
    {
        // XmlException.Message is localised and can quote the offending markup: the first breaks
        // FS-01 §7's "no locale reads", the second breaks FS-09 §5's rule that a detail carries
        // static text plus counts and locations only.
        InvalidContainerException fault = Read(Malformed, PartRequirement.Required)
            .Fault.ShouldBeOfType<InvalidContainerException>();

        string message = fault.Fault.Format(ParseWarnings.Messages);
        message.ShouldContain("not well-formed XML at line");
        message.ShouldContain("column");
        message.ShouldNotContain("clrScheme");
    }

    [Theory]
    [MemberData(nameof(HonouredEncodings))]
    public void An_honoured_declared_encoding_reads(string encoding)
    {
        // UTF-16 is declared but the bytes here are UTF-8; the point under test is the
        // acceptance rule, and XmlReader honours the declaration only to pick a decoder.
        string xml = $"""<?xml version="1.0" encoding="{encoding}"?><root xmlns="{Main}"/>""";
        Outcome outcome = Read(
            xml,
            PartRequirement.Optional,
            bytes: encoding.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase)
                ? Encoding.Unicode.GetBytes(xml)
                : null);

        outcome.Warnings.ShouldBeEmpty(encoding);
        outcome.Fault.ShouldBeNull(encoding);
    }

    [Fact]
    public void A_part_with_no_declaration_reads_as_UTF_8()
    {
        // XML's default. Absent is honoured, not refused.
        Outcome outcome = Read($"""<root xmlns="{Main}"/>""", PartRequirement.Required);

        outcome.Fault.ShouldBeNull();
        outcome.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(UnhonouredEncodings))]
    public void Any_other_declared_encoding_is_W1004(string encoding)
    {
        // §1.4: "Encodings honoured: UTF-8 (with or without BOM) and UTF-16; any other declared
        // encoding → W1004, exit 3."
        Outcome outcome = Read(
            $"""<?xml version="1.0" encoding="{encoding}"?><root xmlns="{Main}"/>""",
            PartRequirement.Required);

        InvalidContainerException fault = outcome.Fault.ShouldBeOfType<InvalidContainerException>();
        fault.Fault.Code.ShouldBe(ParseWarnings.MalformedRequiredPart);
        fault.Fault.Format(ParseWarnings.Messages).ShouldContain(encoding);
    }

    [Theory]
    [MemberData(nameof(Requirements))]
    public void An_unhonoured_encoding_is_fatal_whatever_the_requirement(
        PartRequirement requirement,
        bool fatal)
    {
        // The encoding sentence in §1.4 is unconditional and stands *before* the split, which is
        // scoped to "an XmlException in a required part … in an optional part". So an optional
        // part is refused here too: unlike malformed markup, undecodable bytes have no
        // skip-and-continue branch to take.
        _ = fatal;

        Outcome outcome = Read(
            $"""<?xml version="1.0" encoding="windows-1252"?><root xmlns="{Main}"/>""",
            requirement);

        InvalidContainerException fault = outcome.Fault.ShouldBeOfType<InvalidContainerException>();
        fault.Fault.Code.ShouldBe(ParseWarnings.MalformedRequiredPart);
        fault.Fault.Terminal.ShouldBe(TerminalCondition.InvalidInput);
        fault.Fault.ExitCode.ShouldBe(3);

        // Never the optional code: W1005 promises "part skipped, conversion continues", which
        // is not what happened.
        outcome.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_absurdly_long_declared_encoding_is_bounded_in_the_report()
    {
        // The name is attacker-controlled and unbounded in the file. It is metadata rather than
        // content, but the report still quotes only enough of it to be recognisable.
        string huge = new('z', 4096);
        Outcome outcome = Read(
            $"""<?xml version="1.0" encoding="{huge}"?><root xmlns="{Main}"/>""",
            PartRequirement.Required);

        string message = outcome.Fault.ShouldBeOfType<InvalidContainerException>()
            .Fault.Format(ParseWarnings.Messages);
        message.Length.ShouldBeLessThan(400);
    }

    [Fact]
    public void A_prohibited_DOCTYPE_stays_FS_12s_W8009_and_is_not_relabelled_W1004()
    {
        // §1.4 is explicit that a DOCTYPE rejection is FS-12's W8009. Mapping it to W1004 here
        // would lose the security finding behind a generic parse failure — same exit code,
        // different meaning.
        Outcome outcome = Read(
            """<?xml version="1.0" encoding="UTF-8"?><!DOCTYPE root><root/>""",
            PartRequirement.Required);

        outcome.Fault.ShouldBeOfType<InvalidContainerException>()
            .Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);
    }

    [Fact]
    public void A_depth_breach_stays_FS_12s_resource_limit()
    {
        // A quantitative breach is exit 4, not exit 3: catching only XmlException is what keeps
        // the two apart.
        var deep = new StringBuilder($"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}">""");
        for (int level = 0; level < 40; level++)
        {
            deep.Append("<n>");
        }

        deep.Append("deep");
        for (int level = 0; level < 40; level++)
        {
            deep.Append("</n>");
        }

        deep.Append("</root>");

        Outcome outcome = Read(
            deep.ToString(),
            PartRequirement.Optional,
            limits: ResourceLimits.Defaults with { MaxXmlDepth = 8 });

        ResourceLimitException fault = outcome.Fault.ShouldBeOfType<ResourceLimitException>();
        fault.Kind.ShouldBe(LimitKind.XmlDepth);
        fault.Fault.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void The_markup_compatibility_filter_is_applied_when_asked()
    {
        const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        string xml =
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="http://example.invalid/x"><mc:AlternateContent><mc:Choice Requires="un"><a>no</a></mc:Choice><mc:Fallback><b>yes</b></mc:Fallback></mc:AlternateContent></root>""";

        Read(xml, PartRequirement.Required, applyMarkupCompatibility: true)
            .Value.ShouldBe("root,b");

        // Off, the wrapper and both branches arrive raw — which is what the OPC parts
        // ([Content_Types].xml, .rels) need, since Markup Compatibility has no meaning there.
        Read(xml, PartRequirement.Required, applyMarkupCompatibility: false)
            .Value.ShouldBe("root,AlternateContent,Choice,a,Fallback,b");
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        byte[] container = TestPackage.Of(("xl/part.xml", $"""<root xmlns="{Main}"/>"""));
        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        OpcPart part = package.Parts[0];

        Should.Throw<ArgumentNullException>(() => PartReader.Read(
            null!, governor, report, part, PartRequirement.Optional, static reader => reader.Name));
        Should.Throw<ArgumentNullException>(() => PartReader.Read(
            package, null!, report, part, PartRequirement.Optional, static reader => reader.Name));
        Should.Throw<ArgumentNullException>(() => PartReader.Read(
            package, governor, null!, part, PartRequirement.Optional, static reader => reader.Name));
        Should.Throw<ArgumentNullException>(() => PartReader.Read(
            package, governor, report, null!, PartRequirement.Optional, static reader => reader.Name));
        Should.Throw<ArgumentNullException>(() => PartReader.Read<string>(
            package, governor, report, part, PartRequirement.Optional, null!));
    }

    [Fact]
    public void The_prologue_scanner_finds_only_a_real_declaration()
    {
        XmlPrologue.ParseDeclaration("""<?xml version="1.0" encoding="UTF-8"?><a/>""").ShouldBe("UTF-8");
        XmlPrologue.ParseDeclaration("""<?xml version="1.0" encoding='UTF-8' ?><a/>""").ShouldBe("UTF-8");
        XmlPrologue.ParseDeclaration("""   <?xml encoding = "windows-1252" ?>""").ShouldBe("windows-1252");
        XmlPrologue.ParseDeclaration("""<?xml version="1.0"?><a/>""").ShouldBeNull();
        XmlPrologue.ParseDeclaration("<a/>").ShouldBeNull();
        XmlPrologue.ParseDeclaration(string.Empty).ShouldBeNull();

        // An "encoding" that is not the declaration's: a truncated declaration has no value to
        // read, and an attribute on the root element is not a pseudo-attribute.
        XmlPrologue.ParseDeclaration("""<?xml version="1.0" encoding=""").ShouldBeNull();
        XmlPrologue.ParseDeclaration("""<a encoding="windows-1252"/>""").ShouldBeNull();
    }

    [Fact]
    public void Only_the_two_honoured_encoding_names_are_accepted()
    {
        XmlPrologue.IsHonoured(null).ShouldBeTrue();
        XmlPrologue.IsHonoured("utf-8").ShouldBeTrue();
        XmlPrologue.IsHonoured("UTF-16").ShouldBeTrue();

        // Deliberately not widened to aliases or byte-order-specific spellings: §1.4 names two
        // encodings, and inventing a third acceptance would be a silent scope change.
        XmlPrologue.IsHonoured("utf-16le").ShouldBeFalse();
        XmlPrologue.IsHonoured("unicode").ShouldBeFalse();
        XmlPrologue.IsHonoured("us-ascii").ShouldBeFalse();
        XmlPrologue.IsHonoured(string.Empty).ShouldBeFalse();
    }

    /// <summary>What one <see cref="PartReader.Read{T}"/> call produced.</summary>
    private sealed record Outcome(
        string? Value,
        ContainerGuardException? Fault,
        IReadOnlyList<ReportWarning> Warnings);

    /// <summary>
    /// Puts <paramref name="content"/> in a package as <c>xl/part.xml</c> and reads it, listing
    /// the element names the parse callback saw.
    /// </summary>
    private static Outcome Read(
        string content,
        PartRequirement requirement,
        bool applyMarkupCompatibility = true,
        ResourceLimits? limits = null,
        byte[]? bytes = null)
    {
        byte[] container = bytes is null
            ? TestPackage.Of(("xl/part.xml", content))
            : ZipBuilder.Build([new ZipEntrySpec("xl/part.xml", bytes)]);

        var report = new ReportBuilder(GuardedRun.Messages);
        string? value = null;
        ContainerGuardException? fault = null;

        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor(limits);
        try
        {
            using var package = GuardedPackage.Open(stream, governor);
            OpcPart part = package.Parts.Single(static p =>
                string.Equals(p.Name, "xl/part.xml", StringComparison.Ordinal));

            value = PartReader.Read(
                package,
                governor,
                report,
                part,
                requirement,
                static reader =>
                {
                    var names = new List<string>();
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element)
                        {
                            names.Add(reader.LocalName);
                        }
                    }

                    return string.Join(',', names);
                },
                applyMarkupCompatibility);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
        }

        return new Outcome(value, fault, GraphRun.Seal(report).Warnings);
    }
}
