using Rendlio.Engine;
using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The set of values FS-10 §2's <c>--reference-date</c> admits is exactly the spelling FS-10 §7.1
/// echoes back — no wider, and no narrower.
/// </summary>
/// <remarks>
/// <para>
/// <c>ConvertFontCultureRecalcTests.A_reference_date_that_is_not_an_ISO_date_is_a_usage_error</c>
/// covers the values that are the wrong <em>shape</em>: a one-digit month, a reversed order, a
/// slash, a timestamp, a word, a day February has not got. These are the different question of
/// <em>leniency</em> — values in the right shape that a looser parse would take. They are the knobs
/// on the call rather than the format: <see cref="System.Globalization.DateTimeStyles.None"/>
/// against <c>AllowWhiteSpaces</c> or <c>AllowLeadingSign</c>, and a four-digit <c>yyyy</c> against
/// a <c>y</c> that would accept any width.
/// </para>
/// <para>
/// It matters because the echo does not re-derive this row, it formats the
/// <see cref="DateOnly"/> the reader produced. A value the parse accepts but the form cannot write
/// back identically would make the FS-07 §8.2 document ID depend on how the date was typed rather
/// than on which date it is — two byte-different reports for one run, which is the same defect
/// FS-10 §7.1 rule 5 rules out for the machine's locale.
/// </para>
/// <para>
/// The locale half of that rule needs no row here: <c>Directory.Build.props</c> sets
/// <c>InvariantGlobalization</c> for every executable this repo builds, this binary among them, so
/// the current culture is the invariant one at run time; the CA130x analyzers are errors, so a
/// culture-sensitive call cannot compile without naming its culture; and
/// <c>CanonicalOptionsTests.The_form_is_byte_identical_under_any_current_culture</c> holds the form
/// itself from <c>Rendlio.Engine.Tests</c>, which opts out of invariant mode precisely so that
/// assertion is a real one.
/// </para>
/// </remarks>
public sealed class ConvertReferenceDateStrictnessTests
{
    [Theory]
    [InlineData(" 2026-08-19")]
    [InlineData("2026-08-19 ")]
    [InlineData("\t2026-08-19")]
    [InlineData("999-08-19")]
    [InlineData("20260-08-19")]
    [InlineData("+2026-08-19")]
    public void A_value_the_format_string_did_not_spell_is_refused(string value)
    {
        Refuse("--reference-date", value);
    }

    [Fact]
    public void An_accepted_value_is_echoed_back_in_the_spelling_it_was_typed()
    {
        // The positive half, at the boundary where it could fail: a four-digit year below 1000
        // keeps its leading zero through the parse and through the echo, so the accepted set and
        // the emitted set are the same set. `999-08-19` is refused by the row above, which is what
        // makes this the only spelling of this date the round trip has to hold for.
        ConvertOptions options = Read("--reference-date", "0999-08-19");

        options.ReferenceDate.ShouldBe(new DateOnly(999, 8, 19));

        CanonicalOptions.ToJson(options, ResourceLimits.Defaults)
            .ShouldContain($"\"{CanonicalOptions.ReferenceDateKey}\":\"0999-08-19\"");
    }

    /// <summary>The options a <c>convert</c> command line FS-10 §2 admits resolves to.</summary>
    private static ConvertOptions Read(params string[] options)
    {
        ConvertOptionsReader.TryRead(
            Parse(options),
            CliRun.Host,
            out ConvertOptions? read,
            out UsageError? refusal).ShouldBeTrue(refusal?.Message);

        return read!;
    }

    /// <summary>Asserts FS-10 §2 does not admit a command line, and that it says which row.</summary>
    private static void Refuse(params string[] options)
    {
        ConvertOptionsReader.TryRead(
            Parse(options),
            CliRun.Host,
            out ConvertOptions? read,
            out UsageError? refusal).ShouldBeFalse($"'{string.Join(' ', options)}' was accepted.");

        read.ShouldBeNull();
        refusal.ShouldNotBeNull().Message.ShouldContain("--reference-date");
    }

    /// <summary>A <c>convert</c> command line that matched the grammar.</summary>
    private static ParsedCommandLine Parse(params string[] options)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            ["in.xlsx", CliGrammar.ShortOutputOption, "out.pdf", .. options],
            out ParsedCommandLine? commandLine,
            out UsageError? grammar).ShouldBeTrue(grammar?.Message);

        return commandLine!;
    }
}
