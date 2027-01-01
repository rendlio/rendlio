using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-01 warning table: every code the module's "Warning codes" table declares, present
/// exactly once, formattable, and composable with the other modules' tables.
/// </summary>
public sealed partial class ParseWarningsTests
{
    /// <summary>
    /// The FS-01 "Warning codes" table, transcribed from the FS independently of
    /// <see cref="ParseWarnings.Messages"/> — code *and* template, every row. Deliberately a
    /// second copy: a test that read the table it is checking could only prove the table equals
    /// itself. FS-01 owns W1001–W1099, W2001–W2099 and the W41xx sub-range, and this is every row
    /// it fills.
    /// </summary>
    /// <remarks>
    /// Templates as well as codes, because pinning only the codes let a real defect through: when
    /// FS-01 §6.2 was amended to correct W2007's meaning (an out-of-range <c>@xfId</c> is a
    /// back-pointer and cannot change the resolved format), the code-only check stayed green while
    /// the registered wording kept the superseded claim. The named holes FS-01 writes
    /// (<c>{part}</c>, <c>{detail}</c>) are positional here in order of appearance, which is the
    /// one mechanical rewrite <see cref="ParseWarnings"/> is allowed to make.
    /// </remarks>
    private static readonly (string Code, string Template)[] DeclaredRows =
    [
        ("W1001", "Input is not a ZIP archive (missing PK signature)."),
        ("W1002", "Input is an OLE compound file: {0}."),
        ("W1003", "Required part missing or unreadable: {0}."),
        ("W1004", "Malformed XML in required part {0}: {1}."),
        ("W1005", "Optional part {0} cannot be read; part skipped."),
        ("W1006", "Binary .xlsb workbook: {0}; not supported — save as .xlsx and retry."),
        ("W1008", "Strict Open XML workbook; not supported — save as Excel Workbook (.xlsx) and retry."),
        ("W1009", "Unknown part ignored: {0}."),
        ("W1010", "VBA project present; macros are never executed."),
        ("W1011", "External links present; not refreshed; cached values rendered."),
        ("W1012", "{0} present; ignored."),
        ("W1013", "Comments/notes present; not printed."),
        ("W1015", "{0} data-validation rules skipped."),
        ("W1016", "Cell reference {0} outside sheet limits; cell skipped."),
        ("W1017", "Shared-string index out of range; blank used."),
        ("W1018", "Unknown error literal rendered as text."),
        ("W1019", "Unparseable numeric value rendered as text."),
        ("W1020", "Overlapping merged range {0} dropped."),
        ("W1021", "Embedded object '{0}' not rendered."),
        ("W1022", "ISO date outside date-system range; rendered as text."),
        ("W1023", "Defined name '{0}' is not a literal reference union; ignored for print."),
        ("W1024", "Sheet '{0}' ({1}) not rendered."),
        ("W1025", "Phonetic guide text present{0}."),
        ("W1026", "Table formatting on '{0}' not applied."),
        ("W1027", "Workbook/sheet protection present; no rendering effect."),
        ("W1029", "AlternateContent element skipped (no understood Choice, no Fallback)."),
        ("W1030", "Out-of-order rows/cells in sheet '{0}'; order normalised."),
        ("W2001", "Unknown numFmtId {0}; General used."),
        ("W2002", "Invalid colour on {0}; default substituted."),
        ("W2003", "Pattern fill '{0}' approximated as coverage blend."),
        ("W2004", "Too many gradient fills on a page of sheet '{0}'; some are drawn in visible steps."),
        ("W2005", "Indexed colour {0} out of palette; default used."),
        ("W2006", "dxf index {0} out of range; differential format ignored."),
        ("W2007", "xfId {0} out of range; named-style membership unresolved (no effect on formatting)."),
        ("W2009", "Legacy run properties (outline/shadow/condense/extend) ignored."),
        ("W2010", "Unknown enum value '{0}' on {1}; default used."),
        ("W2011", "A cell format states {0} {1}, which names no record; the default was used."),
        ("W4101", "Image '{0}' transcoded ({1} → png)."),
        ("W4102", "Vector metafile '{0}' ({1}) not rendered."),
        ("W4103", "Image '{0}' ({1}) not rendered."),
        ("W4104", "SVG picture '{0}' not rendered."),
        ("W4105", "SVG picture '{0}': construct '{1}' not carried as written; {2}."),
        ("W4106", "An anchored picture references an image part the package does not hold; not rendered."),
    ];

    // Derived, not a second hand-written list: two lists that must agree is a maintenance trap,
    // and the independence that matters is from the production table, not from itself.
    private static readonly string[] DeclaredCodes = [.. DeclaredRows.Select(static row => row.Code)];

    /// <summary>Every FS-01 row, for the verbatim-template check.</summary>
    public static TheoryData<string, string> DeclaredTemplates
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string code, string template) in DeclaredRows)
            {
                data.Add(code, template);
            }

            return data;
        }
    }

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
    [MemberData(nameof(DeclaredTemplates))]
    public void Every_template_reads_as_the_FS_writes_it(string code, string template)
    {
        // All 39, not just the handful this module raises. "Templates are spec text, never
        // reworded" is the whole module's invariant, and the codes no path emits are exactly the
        // ones whose drift nothing else would notice.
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
    public void W2103_is_registered_by_FS_02_alone_even_though_this_module_emits_it()
    {
        // FS-01 §6.3's id → code resolution raises W2103 (FS-02 §5's carrier table), which makes
        // this the one code this module emits and does not own. FS-00 §8 gives W2100–W2199 to
        // FS-02, whose module already publishes the row — so the emitter reaches for FS-02's
        // constant and this table stays silent about it. Both halves asserted, because either
        // alone would let the wrong fix through: a row added here would throw at composition, and
        // a row missing from both would throw at the first emit.
        ParseWarnings.Messages.Contains(NumberFormatWarnings.BuiltInApproximated).ShouldBeFalse();
        NumberFormatMessages.Messages
            .Contains(NumberFormatWarnings.BuiltInApproximated)
            .ShouldBeTrue();

        WarningMessageTable composed = ParseWarnings.Messages.Combine(NumberFormatMessages.Messages);

        composed.Contains(ParseWarnings.UnknownNumberFormatId).ShouldBeTrue();
        composed.Format(NumberFormatWarnings.BuiltInApproximated, [27, "m/d/yyyy"])
            .ShouldBe("Number format 27 approximated with 'm/d/yyyy'");
        NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInApproximated)
            .ShouldBe(WarningSeverity.Warn);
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
        //
        // W2005 rather than W1017, which carried this assertion until W1017 lost its value hole:
        // the property under test needs a template whose argument is a *number*, since a de-DE
        // leak shows up as the decimal comma and nowhere else.
        var german = new CultureInfo("de-DE");
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = german;
            ParseWarnings.Messages.Format(ParseWarnings.IndexedColourOutOfPalette, [1234.5])
                .ShouldBe("Indexed colour 1234.5 out of palette; default used.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_compound_file_details_are_the_FS_wording()
    {
        // §1.1's message details, which the two W1002 variants carry as arguments. The .xlsb
        // refusal no longer has one: §1.1 gave it its own code, so its whole sentence is a
        // template and lives in the table above.
        ParseWarnings.EncryptedDetail.ShouldBe(
            "password-protected workbook; Rendlio Sheets cannot open encrypted files — remove the password in Excel and retry");
        ParseWarnings.LegacyWorkbookDetail.ShouldBe("legacy binary .xls workbook; save as .xlsx and retry");
    }

    [Fact]
    public void The_xlsb_refusal_message_names_the_format_and_the_remedy()
    {
        // Asserted as the formatted sentence rather than as the template. The template is already
        // pinned to FS-01 twice over (DeclaredRows and the FsTable transcription); what those
        // cannot show is what a user is actually handed, and this sentence is quoted copy — the
        // site's public XLSB position cites it — so it is stable once merged.
        ParseWarnings.Messages.Format(ParseWarnings.BinaryWorkbookRefused, ["xl/workbook.bin"])
            .ShouldBe("Binary .xlsb workbook: xl/workbook.bin; not supported — save as .xlsx and retry.");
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

    [Fact]
    public void No_template_that_reports_a_cell_value_has_a_hole_to_put_it_in()
    {
        // FS-01 §Warning codes: no message argument is ever the text of a cell's `v` or `is`
        // element, because FS-09 §5 forbids the report from carrying cell contents and one code
        // path builds that report in both modes. These four fire only from §4.3's failure
        // branches, where the value in hand *is* the cell's — so the guarantee asserted here is
        // structural rather than behavioural: a future call site cannot leak through a template
        // that has nowhere to put it. The behavioural half is in WorksheetReaderTests, which
        // drives sentinels through the reader and reads the sealed report back.
        foreach (string code in (string[])
        [
            ParseWarnings.SharedStringIndexOutOfRange,
            ParseWarnings.UnknownErrorLiteral,
            ParseWarnings.UnparseableNumericValue,
            ParseWarnings.IsoDateOutOfRange,
        ])
        {
            Arity(code).ShouldBe(0, customMessage: code);
        }

        // The other half of the rule, asserted so that "drop every hole in the table" cannot pass
        // as this fix. W2010 keeps its value hole: the rest of its call sites quote style, colour
        // and fill *attributes*, which are a producer's tokens rather than a user's data. Its one
        // cell-content site (FS-01 OPEN-30 (a)) passes the marker instead of the cell's text.
        Arity(ParseWarnings.UnknownEnumValue).ShouldBe(2);
        ParseWarnings.Messages
            .Format(ParseWarnings.UnknownEnumValue, [ParseWarnings.WithheldValue, """c/v (@t="b")"""])
            .ShouldBe("""Unknown enum value '(withheld)' on c/v (@t="b"); default used.""");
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
