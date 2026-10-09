using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="XmlAttributes"/>'s own contract: what a value outside a schema type's lexical space
/// means (FS-01 OPEN-19's reading — W2010 and a fallback), and the one difference between
/// <see cref="XmlAttributes.ReadBoolean"/> and <see cref="XmlAttributes.ReadOptionalBoolean"/> that
/// the second one exists for.
/// </summary>
/// <remarks>
/// The pair is asserted here rather than only through a reader, because the difference is invisible
/// from a reader that has no default of its own. FS-03 §11.4 makes <c>headerFooter/@scaleWithDoc</c>
/// and <c>@alignWithMargins</c> default to <b>true</b>, so a carrier answering
/// <see langword="false"/> for an absent or malformed attribute would hand FS-03 the inverse of the
/// format's own default (FS-01 §4.10 rule 2). Nothing in a parse can distinguish that from a
/// correctly-read <c>false</c> once the value is on the record — which is exactly why the fallback
/// belongs in a test of its own.
/// </remarks>
public sealed class XmlAttributesTests
{
    private const string Attribute = "headerFooter/@scaleWithDoc";

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    public void The_four_spellings_of_xsd_boolean_read_the_same_both_ways(string value, bool expected)
    {
        // xsd:boolean's whole lexical space (XML Schema Part 2 §3.2.2). Where the file states a
        // value the two readers must agree, or a caller could not choose between them on the
        // strength of the absent case alone.
        var report = new ReportBuilder(GuardedRun.Messages);

        XmlAttributes.ReadBoolean(value, Attribute, report).ShouldBe(expected);
        XmlAttributes.ReadOptionalBoolean(value, Attribute, report).ShouldBe(expected);
        GraphRun.Seal(report).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_absent_attribute_is_false_to_one_reader_and_null_to_the_other()
    {
        // The difference the optional reader exists for. Null is "the file states nothing", which is
        // what lets FS-03 apply its own default; false is "the file states no", which for
        // @scaleWithDoc is the opposite of FS-03 §11.4's default.
        var report = new ReportBuilder(GuardedRun.Messages);

        XmlAttributes.ReadBoolean(null, Attribute, report).ShouldBeFalse();
        XmlAttributes.ReadOptionalBoolean(null, Attribute, report).ShouldBeNull();

        // Absent is not a deviation: the schema makes the attribute optional.
        GraphRun.Seal(report).Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("True")]
    [InlineData("TRUE")]
    [InlineData("yes")]
    [InlineData("")]
    [InlineData(" 1")]
    public void A_value_outside_the_lexical_space_is_W2010_and_null(string value)
    {
        // OPEN-19's reading, and the second half of what the optional reader is for: a malformed
        // value states nothing usable, so it takes the same null as an absent one and the module
        // that owns the default applies it. `True` is not a truth value here — xsd:boolean is
        // case-sensitive — and the type's collapse facet does not reach an attribute this reader is
        // handed already, so a leading space is out of the space too.
        var report = new ReportBuilder(GuardedRun.Messages);

        XmlAttributes.ReadOptionalBoolean(value, Attribute, report).ShouldBeNull();

        ReportWarning warning = GraphRun.Seal(report).Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.UnknownEnumValue);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldContain(Attribute);
    }

    [Fact]
    public void The_location_a_caller_supplies_is_what_the_entry_carries()
    {
        // W2010's message names the schema path and not the thing that carried the bad value, so a
        // per-sheet attribute has to supply its own location or three defaulted sheets produce three
        // byte-identical warnings.
        var report = new ReportBuilder(GuardedRun.Messages);

        XmlAttributes.ReadOptionalBoolean("True", Attribute, report, ReportLocation.ForSheet("Sheet9"))
            .ShouldBeNull();

        GraphRun.Seal(report).Warnings.ShouldHaveSingleItem()
            .Location.ShouldNotBeNull().Sheet.ShouldBe("Sheet9");
    }
}
