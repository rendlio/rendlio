using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <see cref="EcmaPattern"/>: a schema's <c>pattern</c> rule as the dialect the schema declares
/// reads it, rather than as .NET reads it.
/// </summary>
/// <remarks>
/// <para><b>What is under test is the difference, not the engine.</b> Every row below is a pattern
/// whose two readings are not the same — .NET's <c>$</c> before a trailing line feed, .NET's
/// <c>.</c> admitting three of ECMA-262's four line terminators, .NET's <c>-[</c> class
/// subtraction. A row that behaved identically in both dialects would assert nothing here, because
/// the untranslated pattern would pass it.</para>
/// <para><b>Compiled the way production compiles it.</b> The rules are taken through
/// <see cref="RegionalProfileSchema.Parse"/> rather than through a <see cref="Regex"/> built here,
/// so what these rows measure is the pattern a profile file is actually held to — translation,
/// options and all. A second construction in the test would be a second copy of the very thing
/// <see cref="EcmaPattern"/> exists to prevent.</para>
/// <para><b>The refusals are the other half.</b> A construct whose readings differ and that is not
/// translated is a broken build, so the sweep at the end asserts that each is refused and named.
/// <c>RegionalProfileSchemaTests</c> carries the row that proves the refusal reaches
/// <see cref="RegionalProfileSchema.Parse"/> as an <see cref="InvalidOperationException"/>; what is
/// asserted here is which constructs earn one.</para>
/// </remarks>
public sealed class EcmaPatternTests
{
    /// <summary>The shipped schema's only patterned rule, as <c>name</c> states it.</summary>
    private const string ShippedNameRule = "^[A-Za-z0-9][A-Za-z0-9._-]*$";

    /// <summary>U+2028, one of the three line terminators .NET's <c>.</c> admits and ECMA-262's does not.</summary>
    private static readonly string LineSeparator = ((char)0x2028).ToString();

    /// <summary>U+2029, the fourth of ECMA-262's line terminators.</summary>
    private static readonly string ParagraphSeparator = ((char)0x2029).ToString();

    /// <summary>
    /// The shipped rule's anchors are translated into the dialect's, and the trailing line feed
    /// .NET admits is refused.
    /// </summary>
    /// <remarks>
    /// The one divergence the shipped document is exposed to, measured at the rule rather than
    /// through a run: <c>RegionalProfileSchemaRefusalTests</c> asserts the exit code for the same
    /// name, and this asserts that the rule itself is what refuses it.
    /// </remarks>
    [Fact]
    public void The_shipped_rule_is_anchored_to_the_ends_of_the_input()
    {
        Regex rule = Compiled(ShippedNameRule);

        rule.ToString().ShouldBe(@"\A[A-Za-z0-9][A-Za-z0-9._-]*\z");

        rule.IsMatch("acme").ShouldBeTrue("'acme' is what the rule admits.");
        rule.IsMatch("acme\n").ShouldBeFalse("ECMA-262's '$' matches only at the end of the input.");
        rule.IsMatch("acme\r\n").ShouldBeFalse();
        rule.IsMatch("\nacme").ShouldBeFalse();
        rule.IsMatch("a@b").ShouldBeFalse();
    }

    /// <summary>
    /// The rules are matched by an engine with no backtracking, so a pattern's cost is a property
    /// of the pattern rather than of the value a file hands it.
    /// </summary>
    /// <remarks>
    /// A <c>pattern</c> stated beside no <c>maxLength</c> hands an unbounded string from a user's
    /// file to the matcher, and this is the guarantee that makes that safe. It is asserted
    /// structurally rather than by timing a match, because a stopwatch in a test measures how busy
    /// the machine is — the same objection <c>RegexMatchTimeoutPolicyTests</c> makes to the other
    /// cure.
    /// </remarks>
    [Fact]
    public void The_rules_are_matched_in_linear_time()
    {
        Compiled(ShippedNameRule).Options.HasFlag(RegexOptions.NonBacktracking).ShouldBeTrue();
    }

    /// <summary>
    /// A rule with a top-level alternation keeps its meaning: each branch is anchored, and the two
    /// are not silently joined.
    /// </summary>
    /// <remarks>
    /// The trap in the other shape of this fix. Wrapping the schema's pattern as
    /// <c>^(?:…)$</c> is safe, wrapping it as <c>^…$</c> is not — <c>^a$|^b$</c> wrapped naively
    /// admits anything ending in <c>b</c>. Translating the anchors leaves the pattern's own
    /// structure alone, and this row is what says so.
    /// </remarks>
    [Fact]
    public void An_alternation_keeps_its_branches()
    {
        Regex rule = Compiled("^a$|^b$");

        rule.IsMatch("a").ShouldBeTrue();
        rule.IsMatch("b").ShouldBeTrue();
        rule.IsMatch("ab").ShouldBeFalse();
        rule.IsMatch("a\n").ShouldBeFalse();
    }

    /// <summary>
    /// An unanchored rule stays unanchored — JSON Schema's <c>pattern</c> is a search, not a
    /// whole-string match.
    /// </summary>
    /// <remarks>
    /// JSON Schema 2020-12 §6.3.3 does not anchor <c>pattern</c> implicitly, so a rule of <c>b</c>
    /// is satisfied by <c>abc</c>. The fix must not tighten that: a translation that required the
    /// match to span the input would refuse documents a conforming reader accepts, which is the
    /// same defect as this one with its sign flipped.
    /// </remarks>
    [Fact]
    public void An_unanchored_rule_is_still_a_search()
    {
        Regex rule = Compiled("b");

        rule.IsMatch("abc").ShouldBeTrue();
        rule.IsMatch("b\n").ShouldBeTrue("the rule states no anchor, so the line feed is irrelevant.");
        rule.IsMatch("ac").ShouldBeFalse();
    }

    /// <summary>
    /// <c>.</c> admits what ECMA-262's admits: everything but its four line terminators, where
    /// .NET's excludes one.
    /// </summary>
    [Theory]
    [InlineData("x", true)]
    [InlineData(" ", true)]
    [InlineData("\t", true)]
    [InlineData("\n", false)]
    [InlineData("\r", false)]
    public void A_dot_excludes_every_line_terminator_the_dialect_names(string value, bool admitted)
    {
        Compiled("^.$").IsMatch(value).ShouldBe(admitted);
    }

    /// <summary>
    /// The two line terminators above ASCII, which .NET's <c>.</c> admits and ECMA-262's does not.
    /// </summary>
    /// <remarks>
    /// Separate from the theory because an inline row carrying a raw U+2028 would put a line
    /// terminator into this source file — which is what the characters are.
    /// </remarks>
    [Fact]
    public void A_dot_excludes_the_two_line_terminators_above_ASCII()
    {
        Regex rule = Compiled("^.$");

        rule.IsMatch(LineSeparator).ShouldBeFalse();
        rule.IsMatch(ParagraphSeparator).ShouldBeFalse();
    }

    /// <summary>
    /// A <c>[</c> inside a character class is the character itself, as ECMA-262 reads it — not the
    /// start of .NET's class subtraction.
    /// </summary>
    /// <remarks>
    /// <c>^[a-c-[b]]$</c> is two different rules. .NET reads <c>[a-c-[b]]</c> as "a or c" and the
    /// whole pattern as one character; ECMA-262 reads the class as "a to c, '-', '[' or 'b'" and
    /// the <c>]</c> after it as a literal, so the rule is two characters ending in <c>]</c>. The
    /// row asserts the second reading, which is the one the document asks for.
    /// </remarks>
    [Fact]
    public void A_bracket_inside_a_class_is_a_literal_and_not_a_subtraction()
    {
        Regex rule = Compiled("^[a-c-[b]]$");

        rule.IsMatch("b]").ShouldBeTrue("ECMA-262 has no class subtraction, so 'b' is in the class.");
        rule.IsMatch("-]").ShouldBeTrue();
        rule.IsMatch("[]").ShouldBeTrue();
        rule.IsMatch("a").ShouldBeFalse(".NET's reading — one character, 'b' subtracted — is not the dialect's.");
    }

    /// <summary>
    /// The escapes both dialects read the same way survive the translation, character for
    /// character.
    /// </summary>
    [Fact]
    public void The_escapes_both_dialects_share_are_kept()
    {
        Regex rule = Compiled(@"^\$\x41B\.\[$");

        rule.IsMatch("$AB.[").ShouldBeTrue();
        rule.IsMatch("xAB.[").ShouldBeFalse();
    }

    /// <summary>
    /// One row per construct whose two readings differ and that this type does not translate: each
    /// is refused, and the refusal names it.
    /// </summary>
    /// <remarks>
    /// <para>The refusal is the design and not a gap. A rule enforced in a dialect the document
    /// does not declare is a second copy of that rule, and the copy drifts where nobody is looking
    /// — which is the defect the whole translation exists to close. So a schema that grows one of
    /// these is a broken build until the translation grows with it.</para>
    /// <para>The last three rows are patterns neither dialect accepts. They are here to pin where
    /// the refusal comes from: a trailing backslash, an unterminated class and a short hex escape
    /// are caught by the scan with an offset, rather than reaching <see cref="Regex"/> to be
    /// reported as a parse error with none.</para>
    /// </remarks>
    [Theory]
    [InlineData("a digit class", @"^\d+$", @"\d")]
    [InlineData("a word class", @"^\w+$", @"\w")]
    [InlineData("a whitespace class", @"^\s+$", @"\s")]
    [InlineData("a word boundary", @"\bx", @"\b")]
    [InlineData("a Unicode category", @"^\p{L}+$", @"\p")]
    [InlineData("a .NET-only anchor", @"^x\z", @"\z")]
    [InlineData("a back-reference", @"^(a)\1$", @"\1")]
    [InlineData("a look-ahead", "^(?=a)a$", "(?")]
    [InlineData("a named group", "^(?<letter>a)$", "(?")]
    [InlineData("an inline option", "^(?i)a$", "(?")]
    [InlineData("an empty class", "^[]$", "empty character class")]
    [InlineData("a trailing backslash", @"^a\", "trailing")]
    [InlineData("a class that is never closed", "^[abc", "never closed")]
    [InlineData("a short hex escape", @"^\x4$", "hexadecimal")]
    public void A_construct_the_two_dialects_read_differently_is_refused(string label, string pattern, string named)
    {
        EcmaPattern.TryTranslate(pattern, out string? translated, out string? why)
            .ShouldBeFalse($"{label} has no translation into .NET's dialect, so it may not be enforced as one.");

        translated.ShouldBeNull();
        why.ShouldNotBeNull();
        why.ShouldContain(named);
        why.ShouldContain("ECMA-262");
    }

    /// <summary>
    /// The control for the sweep above: a pattern built only from constructs both dialects share is
    /// translated, and the translation is the pattern itself once its anchors are the dialect's.
    /// </summary>
    /// <remarks>
    /// Without it every row above could refuse for a reason that has nothing to do with the
    /// construct it names — a scan that refused everything would be green.
    /// </remarks>
    [Fact]
    public void The_pattern_those_rows_perturb_is_translated()
    {
        EcmaPattern.TryTranslate(@"^(?:a|b)[c-e]{1,2}\-x*$", out string? translated, out string? why)
            .ShouldBeTrue(why);

        translated.ShouldBe(@"\A(?:a|b)[c-e]{1,2}\-x*\z");
        why.ShouldBeNull();
    }

    /// <summary>
    /// A rule stated as the dialect states it, compiled the way <see cref="RegionalProfileSchema"/>
    /// compiles a profile's.
    /// </summary>
    /// <param name="pattern">The <c>pattern</c> rule, as a schema would spell it.</param>
    /// <returns>The compiled rule a document would be held to.</returns>
    private static Regex Compiled(string pattern)
    {
        string schema = $$"""
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "additionalProperties": false,
              "required": ["name"],
              "properties": {
                "name": { "type": "string", "pattern": {{JsonSerializer.Serialize(pattern)}} }
              }
            }
            """;

        Regex? compiled = RegionalProfileSchema.Parse(Encoding.UTF8.GetBytes(schema)).Fields[0].Pattern;

        compiled.ShouldNotBeNull();
        return compiled;
    }
}
