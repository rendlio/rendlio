using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-01 warning table: every code the module's "Warning codes" table declares, present
/// exactly once, formattable, and composable with the other modules' tables.
/// </summary>
public sealed partial class ParseWarningsTests
{
    /// <summary>
    /// The FS-01 "Warning codes" table, written out independently of
    /// <see cref="ParseWarnings.Messages"/>. Deliberately a second copy: a test that read the
    /// table it is checking could only prove the table equals itself. FS-01 owns W1001–W1099,
    /// W2001–W2099 and the W41xx sub-range, and this is every row it fills.
    /// </summary>
    private static readonly string[] DeclaredCodes =
    [
        "W1001", "W1002", "W1003", "W1004", "W1005", "W1008", "W1009", "W1010", "W1011", "W1012",
        "W1013", "W1015", "W1016", "W1017", "W1018", "W1019", "W1020", "W1021", "W1022", "W1023",
        "W1024", "W1025", "W1026", "W1027", "W1029",
        "W2001", "W2002", "W2003", "W2004", "W2005", "W2006", "W2007", "W2009", "W2010",
        "W4101", "W4102",
    ];

    /// <summary>Codes this work item's own code paths raise, with the template they must read.</summary>
    public static TheoryData<string, string> EmittedTemplates => new()
    {
        { ParseWarnings.RequiredPartMissing, "Required part missing or unreadable: {0}." },
        { ParseWarnings.MalformedRequiredPart, "Malformed XML in required part {0}: {1}." },
        { ParseWarnings.MalformedOptionalPart, "Malformed XML in optional part {0}; part skipped." },
        { ParseWarnings.StrictNamespace, "Strict OOXML namespace not supported until M5." },
        { ParseWarnings.UnknownPart, "Unknown part ignored: {0}." },
        {
            ParseWarnings.AlternateContentSkipped,
            "AlternateContent element skipped (no understood Choice, no Fallback)."
        },
    };

    [Fact]
    public void Every_code_the_FS_declares_is_in_the_table()
    {
        foreach (string code in DeclaredCodes)
        {
            ParseWarnings.Messages.Contains(code).ShouldBeTrue(code);
        }
    }

    [Fact]
    public void The_table_declares_nothing_the_FS_does_not()
    {
        // The two directions are separate tests because they fail for opposite reasons: a
        // missing row is an unemittable code, an extra row is a code no FS table documents.
        Codes().ShouldBe(DeclaredCodes, ignoreOrder: true);
    }

    [Fact]
    public void Every_code_round_trips_through_Format()
    {
        foreach (string code in DeclaredCodes)
        {
            object?[] arguments = [.. Enumerable.Range(0, Arity(code)).Select(
                static index => (object?)("arg" + index.ToString(CultureInfo.InvariantCulture)))];

            string message = ParseWarnings.Messages.Format(code, arguments);

            message.ShouldNotBeNullOrWhiteSpace(code);
            foreach (object? argument in arguments)
            {
                message.ShouldContain((string)argument!, customMessage: code);
            }

            // No stray brace survives formatting: an unescaped one would mean a template
            // placeholder the arity walk did not see.
            message.ShouldNotContain("{", customMessage: code);
            message.ShouldNotContain("}", customMessage: code);
        }
    }

    [Fact]
    public void No_template_kept_a_named_placeholder()
    {
        // FS-01 writes named holes ({part}, {detail}); WarningMessageTable.Format is
        // string.Format, which only understands positional ones. A row that kept the FS spelling
        // would throw FormatException at the moment it fired, in production, at the decision
        // point it was meant to report.
        foreach (string code in DeclaredCodes)
        {
            foreach (Match match in Placeholder().Matches(Template(code)))
            {
                int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _)
                    .ShouldBeTrue($"{code} carries a non-positional placeholder '{match.Value}'");
            }
        }
    }

    [Theory]
    [MemberData(nameof(EmittedTemplates))]
    public void The_codes_this_module_raises_read_as_the_FS_writes_them(string code, string template)
    {
        Template(code).ShouldBe(template);
    }

    [Fact]
    public void Every_declared_constant_has_a_row_and_every_row_has_a_constant()
    {
        // Catches the two halves of a half-finished addition: a const with no template (throws
        // when it fires) and a template no const names (unreachable by construction).
        string[] constants =
        [
            .. typeof(ParseWarnings)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(static field => field is { IsLiteral: true, FieldType: { } type } && type == typeof(string))
                .Select(static field => (string)field.GetRawConstantValue()!)
                .Where(static value => WarningMessageTable.CodePattern().IsMatch(value)),
        ];

        constants.ShouldBe(DeclaredCodes, ignoreOrder: true);
    }

    [Fact]
    public void The_table_claims_nothing_from_another_modules_range()
    {
        // FS-00 §8 partitions the code space: W3xxx is FS-03's, W6xxx FS-11's, W8xxx FS-12's.
        // A stray row here would not collide until some other module composed its own table.
        foreach (string foreign in (string[])["W3016", "W5001", "W6001", "W6002", "W8001", "W8009", "W9999"])
        {
            ParseWarnings.Messages.Contains(foreign).ShouldBeFalse(foreign);
        }
    }

    [Fact]
    public void The_table_composes_with_the_FS_12_table_without_a_collision()
    {
        // WarningMessageTable.Combine throws rather than picking a winner, so this is the whole
        // "registered exactly once" property: FS-01 and FS-12 must partition the code space.
        WarningMessageTable composed = SecurityWarnings.Messages.Combine(ParseWarnings.Messages);

        foreach (string code in DeclaredCodes)
        {
            composed.Contains(code).ShouldBeTrue(code);
        }

        composed.Contains(SecurityWarnings.DtdProhibited).ShouldBeTrue();
    }

    [Fact]
    public void Composing_the_table_with_itself_is_refused()
    {
        // The failure mode item 7 of this work item exists to prevent: two FS-01 tables both
        // carrying W1001 is a hard error at composition, not a merge.
        Should.Throw<ArgumentException>(() => ParseWarnings.Messages.Combine(ParseWarnings.Messages));
    }

    [Fact]
    public void Formatting_is_culture_invariant()
    {
        // FS-01 §7: no locale reads. The table formats through the invariant culture, so a
        // warning reads the same on every host — asserted here rather than assumed because this
        // test project deliberately runs with globalization enabled.
        var german = new CultureInfo("de-DE");
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = german;
            ParseWarnings.Messages.Format(ParseWarnings.SharedStringIndexOutOfRange, [1234.5])
                .ShouldBe("Shared-string index 1234.5 out of range; blank used.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_xlsb_and_compound_file_details_are_the_FS_wording()
    {
        // §1.1's message details, which the W1002 and W1003 variants carry as arguments.
        ParseWarnings.EncryptedDetail.ShouldBe(
            "password-protected workbook; Rendlio cannot open encrypted files — remove the password in Excel and retry");
        ParseWarnings.LegacyWorkbookDetail.ShouldBe("legacy binary .xls workbook; save as .xlsx and retry");
        ParseWarnings.BinaryWorkbookDetail.ShouldBe("binary .xlsb main part; save as .xlsx and retry");
    }

    [Fact]
    public void The_phonetic_template_carries_its_optional_clause_as_an_argument()
    {
        // FS-01 spells W1025 with an optional clause rather than a named hole:
        // "Phonetic guide text present{, displayed but not rendered}." One code carries one
        // template, so the clause is the argument — empty for the info branch, the clause itself
        // for the warn-plus-unsupported branch.
        ParseWarnings.Messages.Format(ParseWarnings.PhoneticGuidePresent, [string.Empty])
            .ShouldBe("Phonetic guide text present.");
        ParseWarnings.Messages.Format(
            ParseWarnings.PhoneticGuidePresent,
            [ParseWarnings.PhoneticDisplayedDetail])
            .ShouldBe("Phonetic guide text present, displayed but not rendered.");
    }

    [GeneratedRegex(@"\{([^}]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    /// <summary>
    /// The codes the table actually holds, found by probing every number in the ranges FS-01
    /// owns. <see cref="WarningMessageTable"/> exposes no enumerator — by design, it is a lookup
    /// — so the set is discovered rather than read, which is what makes the comparison against
    /// <see cref="DeclaredCodes"/> mean something.
    /// </summary>
    private static IEnumerable<string> Codes()
    {
        foreach (int block in (int[])[1000, 2000, 4100])
        {
            for (int offset = 0; offset < 100; offset++)
            {
                string code = "W" + (block + offset).ToString(CultureInfo.InvariantCulture);
                if (ParseWarnings.Messages.Contains(code))
                {
                    yield return code;
                }
            }
        }
    }

    private static string Template(string code) => ParseWarnings.Messages.Format(
        code,
        [.. Enumerable.Range(0, Arity(code)).Select(static index => (object?)("{" + index.ToString(
            CultureInfo.InvariantCulture) + "}"))]);

    /// <summary>
    /// How many positional holes a template has, found by formatting with growing argument
    /// counts until it stops throwing.
    /// </summary>
    private static int Arity(string code)
    {
        for (int count = 0; count <= 8; count++)
        {
            try
            {
                ParseWarnings.Messages.Format(
                    code,
                    [.. Enumerable.Range(0, count).Select(static _ => (object?)"x")]);
                return count;
            }
            catch (FormatException)
            {
                // Too few arguments for the template; try one more.
            }
        }

        throw new InvalidOperationException(
            $"Template for '{code}' never formatted: it needs more than 8 arguments, or it kept a "
                + "named placeholder such as {part} that string.Format cannot resolve.");
    }
}
