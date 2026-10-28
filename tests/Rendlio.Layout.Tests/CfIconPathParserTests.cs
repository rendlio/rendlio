using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The path grammar of <c>spec/icons/cf-icons.json</c>: the IR's own subset (FS-08 §3.1) written as
/// text, and nothing wider.
/// <para>
/// Both halves are asserted. What the parser accepts, because the asset is authored against it; and
/// what it refuses, because the whole reason a hand-authored asset gets a narrow parser rather than
/// an SVG one is that the wider language's shorthands turn an authoring slip into a different
/// picture instead of a build error.
/// </para>
/// </summary>
public sealed class CfIconPathParserTests
{
    [Fact]
    public void A_path_of_every_command_parses_to_the_segments_FS_08_3_1_declares()
    {
        CfIconPathParser.TryParse("M 0 0 L 1 0 C 1 0.5 0.5 1 0 1 Z", out IrPathSeg[]? path, out string error)
            .ShouldBeTrue(error);

        path!.Length.ShouldBe(4);
        path[0].Cmd.ShouldBe('M');
        path[0].Args.ShouldBe([0.0, 0.0]);
        path[1].Cmd.ShouldBe('L');
        path[1].Args.ShouldBe([1.0, 0.0]);
        path[2].Cmd.ShouldBe('C');
        path[2].Args.ShouldBe([1.0, 0.5, 0.5, 1.0, 0.0, 1.0]);
        path[3].Cmd.ShouldBe('Z');
        path[3].Args.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("M0 0L1 1", "no separator around the command letters")]
    [InlineData("M0,0L1,1", "commas as the separator")]
    [InlineData("M 0,0 L 1,1", "commas and spaces mixed")]
    [InlineData("  M 0 0 L 1 1  ", "leading and trailing spaces")]
    public void Separators_are_optional_and_comma_or_space(string text, string why)
    {
        CfIconPathParser.TryParse(text, out IrPathSeg[]? path, out string error).ShouldBeTrue($"{why}: {error}");
        path!.Length.ShouldBe(2);
        path[1].Args.ShouldBe([1.0, 1.0]);
    }

    [Fact]
    public void A_path_may_carry_several_subpaths()
    {
        // The pattern-fill RFC (FS-08 OPEN-1) settled that one fillPath may carry many closed
        // subpaths; the asset uses that for the two bars of a cross and the four bars of a rating.
        CfIconPathParser.TryParse("M 0 0 L 1 1 Z M 1 0 L 0 1 Z", out IrPathSeg[]? path, out string error)
            .ShouldBeTrue(error);

        path!.Length.ShouldBe(6);
        path.Count(segment => segment.Cmd == 'M').ShouldBe(2);
    }

    [Theory]
    [InlineData("M -0.5 0 L 1 1", -0.5)]
    [InlineData("M 0.0625 0 L 1 1", 0.0625)]
    [InlineData("M 12 0 L 1 1", 12.0)]
    public void Numbers_are_an_optional_sign_digits_and_an_optional_fraction(string text, double expected)
    {
        CfIconPathParser.TryParse(text, out IrPathSeg[]? path, out string error).ShouldBeTrue(error);
        path![0].Args[0].ShouldBe(expected);
    }

    [Fact]
    public void Numbers_are_read_invariantly()
    {
        // The engine is built with InvariantGlobalization, but the rule this pins is the one that
        // outlives that setting: a decimal point is a decimal point in the asset regardless of what
        // the host would call a group separator, so the same bytes give the same geometry anywhere.
        CfIconPathParser.TryParse("M 0.75 0.25 L 1 1", out IrPathSeg[]? path, out string error)
            .ShouldBeTrue(error);

        path![0].Args.ShouldBe([0.75, 0.25]);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Numbers_are_read_invariantly_under_a_host_culture_that_disagrees(string culture)
    {
        // The row above names the rule but cannot falsify it: it runs under the runner's own
        // culture, so it would pass unchanged if TryReadNumber read CultureInfo.CurrentCulture
        // instead of the invariant one. Under a comma-decimal culture that swap turns every
        // coordinate in the asset into a refusal, and this is the row that says so. This project
        // opts out of InvariantGlobalization (see its csproj), which is what lets a named culture
        // be installed here at all.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The control, in the parser's own terms: same text, same NumberStyles, ambient culture
            // instead of the invariant one — and it does not read. Without this the assertion below
            // could be passing because the installed culture does nothing on this host.
            double.TryParse(
                "0.75",
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture,
                out _).ShouldBeFalse($"'{culture}' does not read '0.75' as this host has it");

            CfIconPathParser.TryParse("M 0.75 0.25 L 0.5 1", out IrPathSeg[]? path, out string error)
                .ShouldBeTrue(error);

            path![0].Args.ShouldBe([0.75, 0.25]);
            path[1].Args.ShouldBe([0.5, 1.0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("", "the path is empty")]
    [InlineData("   ", "the path is empty")]
    [InlineData("L 0 0", "a path starts with M")]
    [InlineData("Z", "a path starts with M")]
    [InlineData("m 0 0 l 1 1", "'m' is not a path command")]
    [InlineData("M 0 0 l 1 1", "'l' is not a path command")]
    [InlineData("M 0 0 A 1 1 0 0 1 1 1", "'A' is not a path command")]
    [InlineData("M 0 0 Q 1 1 0 1", "'Q' is not a path command")]
    [InlineData("M 0 0 H 1", "'H' is not a path command")]
    [InlineData("M 0 0 L 1", "argument 2 is missing")]
    [InlineData("M 0 0 C 1 1 1 1", "argument 5 is missing")]
    [InlineData("M 0 0 L 1 1 2 2", "'2' is not a path command")]
    [InlineData("M 0 0 L 1e-3 1", "argument 2 is not a number: 'e' where a digit was expected")]
    [InlineData("M 0 0 L .5 1", "argument 1 is not a number: '.' where a digit was expected")]
    [InlineData("M 0 0 L +1 1", "argument 1 is not a number: '+' where a digit was expected")]
    [InlineData("M 0 0 L 1. 1", "a decimal point with no digits after it")]
    [InlineData("M 0 0 L 1 1 !", "'!' is not a path command")]
    [InlineData("M 0 0\nL 1 1", "'\n' is not a path command")]
    public void The_grammar_refuses_everything_outside_the_IR_subset(string text, string expected)
    {
        CfIconPathParser.TryParse(text, out IrPathSeg[]? path, out string error).ShouldBeFalse();
        path.ShouldBeNull();
        error.ShouldContain(expected);
    }

    [Fact]
    public void Implicit_repetition_of_a_command_is_refused_rather_than_read_as_SVG_would()
    {
        // "L 1 1 2 2" is two line segments in SVG. Here it is an error, because the same text is
        // also what an argument-count slip looks like, and reading it as SVG would silently accept
        // a glyph whose author meant something else.
        CfIconPathParser.TryParse("M 0 0 L 0.2 0.2 0.4 0.4 Z", out _, out string error).ShouldBeFalse();
        error.ShouldContain("'0' is not a path command");
    }

    [Fact]
    public void A_parsed_path_satisfies_the_IR_validator_that_will_see_it_later()
    {
        CfIconPathParser.TryParse("M 0 0 C 0.5 0 1 0.5 1 1 L 0 1 Z", out IrPathSeg[]? path, out string error)
            .ShouldBeTrue(error);

        IrProbe.Validate(new IrFillPathOp(path!, 0x000000FFu, IrFillRule.Nonzero)).ShouldBeEmpty();
    }

    [Fact]
    public void Null_input_is_a_programming_error_not_a_parse_failure()
    {
        Should.Throw<ArgumentNullException>(() => CfIconPathParser.TryParse(null!, out _, out _));
    }
}
