using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="ShapeWarnings"/> against the document it transcribes: FS-19's own "Warning codes"
/// table, and against the two neighbours it shares FS-00 §8's <c>W4xxx</c> row with.
/// </summary>
/// <remarks>
/// <para>
/// A table registered in code is a hand copy, and a hand copy of a document that keeps moving is
/// exactly as trustworthy as the last time somebody re-read it. So these tests read
/// <c>docs/FS/FS-19-drawing-shapes.md</c> — the only copy that is normative — and pin both columns
/// to it. Same shape, and the same reason, as <see cref="Fs03WarningTableTests"/>.
/// </para>
/// <para>
/// <b>There is no severity-of-an-emitted-code half here, and that is the whole state of this
/// front.</b> RE-1228 writes FS-19, its registry rows and its five fixtures and renders nothing, so
/// no code below has an emit site to drive. <see cref="Fs03WarningTableTests"/>'s
/// <c>EmittedCodes</c> covers exactly that gap for its own module and says so ("the child that
/// raises one brings its drive here"); the same applies to every row of this table, and RE-1162's
/// rendering phases bring the drives. What stands in for it meanwhile is
/// <c>ShapeWarnings.Severity</c> — the accessor those drives will read — asserted against the FS
/// column directly, because a severity round-tripped through <see cref="ReportBuilder"/> is the
/// caller's own argument coming back.
/// </para>
/// <para>
/// <b>The collision check is the load-bearing one.</b> FS-00 §8 splits <c>W4xxx</c> three ways —
/// FS-05 W4001–W4099, FS-01 W4101–W4199, FS-19 W4201–W4299 — and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a re-used code
/// is a hard failure at composition in whichever run happens to compose both tables first. That is a
/// failure an operator meets in the middle of a conversion and a test meets here instead.
/// </para>
/// </remarks>
public sealed partial class Fs19WarningTableTests
{
    private const string Fs19 = "docs/FS/FS-19-drawing-shapes.md";
    private const string WarningCodesHeading = "## Warning codes";

    /// <summary>The first code of FS-19's sub-range (FS-00 §8).</summary>
    private const int RangeStart = 4201;

    /// <summary>The last code of FS-19's sub-range.</summary>
    private const int RangeEnd = 4299;

    /// <summary>Every row of FS-19's table: code and message template, as the FS writes them.</summary>
    public static TheoryData<string, string> FsRows
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string code, string _, string message) in WarningTable())
            {
                data.Add(code, message);
            }

            return data;
        }
    }

    [Fact]
    public void The_FS_document_still_holds_the_table_this_class_transcribes()
    {
        // Read before anything is compared to it: a row parser that matched nothing would make
        // every theory below vacuous and all of them would pass. The loose count is every line in
        // the section that opens a code cell at all, so a reformatted table fails here rather than
        // silently shrinking the set under test.
        string section = WarningCodesSection();
        (string Code, string Severity, string Message)[] rows = WarningTable();

        rows.Length.ShouldBe(CodeRowStart().Count(section));
        rows.Length.ShouldBeGreaterThan(10);

        // In FS order, not as a set, so a row inserted in the middle of the FS table is visible as
        // one. Both directions: a code the FS drops has to leave the registration, and a code
        // registered here that the FS never states is a code no document owns.
        rows.Select(static row => row.Code).ShouldBe(RegisteredCodes());
    }

    [Fact]
    public void Every_registered_code_is_inside_the_sub_range_FS_00_gives_this_module()
    {
        foreach (string code in RegisteredCodes())
        {
            code.ShouldStartWith("W4");
            int.Parse(code[1..], CultureInfo.InvariantCulture).ShouldBeInRange(RangeStart, RangeEnd);
        }
    }

    /// <summary>
    /// The three tables that share FS-00 §8's <c>W4xxx</c> row compose, which is the only form the
    /// "the range must be clean" claim can take.
    /// </summary>
    /// <remarks>
    /// <see cref="WarningMessageTable.Combine"/> throws on a duplicate code rather than picking a
    /// winner, so this is not a set comparison dressed up — it is the composition itself, run here
    /// instead of in a conversion. FS-01's half of the range lives in
    /// <c>Rendlio.Ooxml.ParseWarnings</c>; FS-05's lives in <c>Rendlio.Charts</c>, which this
    /// project does not reference, so that half is asserted through the numeric partition below
    /// rather than by composing its table.
    /// </remarks>
    [Fact]
    public void This_modules_table_composes_with_the_other_owners_of_the_W4xxx_range()
    {
        WarningMessageTable combined = Should.NotThrow(
            () => ParseWarnings.Messages.Combine(ShapeWarnings.Messages));

        foreach (string code in RegisteredCodes())
        {
            combined.Contains(code).ShouldBeTrue(code);
        }

        // And the partition itself, read off FS-00 §8 rather than assumed: every W4xxx code
        // ParseWarnings registers is FS-01's, so none of them may fall inside this module's range.
        foreach (string code in ParseWarnings.Messages is not null
            ? RegisteredCodesOf(typeof(ParseWarnings))
            : [])
        {
            if (!code.StartsWith("W4", StringComparison.Ordinal))
            {
                continue;
            }

            int.Parse(code[1..], CultureInfo.InvariantCulture)
                .ShouldBeLessThan(RangeStart, $"{code} is inside FS-19's sub-range");
        }
    }

    [Theory]
    [MemberData(nameof(FsRows))]
    public void Every_row_the_FS_writes_is_registered_with_the_FS_wording(string code, string message)
    {
        ShapeWarnings.Messages.Contains(code).ShouldBeTrue(code);

        // The one rewrite ShapeWarnings is allowed to make, applied here rather than assumed: FS-19
        // writes named holes and WarningMessageTable.Format is string.Format, so the holes become
        // positional in order of appearance. Everything else must be the FS text.
        Template(code).ShouldBe(Positional(message), code);
    }

    [Fact]
    public void Every_code_this_module_declares_has_a_template_that_formats()
    {
        // The direction the FS-driven theories cannot take: a constant with no row in the table is
        // a code that throws the first time a call site names it, and a row with an unescaped brace
        // is one that throws FormatException there instead — both on an operator's machine, in the
        // middle of a conversion.
        foreach (string code in RegisteredCodes())
        {
            ShapeWarnings.Messages.Contains(code).ShouldBeTrue(code);
            Should.NotThrow(() => Template(code), code);
        }
    }

    /// <summary>
    /// The word five of these rows carried until RE-1384, and the reason it may not come back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// W4203, W4206, W4207, W4213 and W4214 each said <em>provisional</em> of a value FS-19 states
    /// as measured — §4.1's fifty-four coverages, §5.1's eleven dash arrays, §5.2's arrowhead rule,
    /// §10.1's title-band and print-area rules — and W4213's named a rule §10.1 had stopped stating
    /// at all. <b>Not one of them was falsified by a change to this table.</b> The measurement
    /// landed in four other sections of the same document, in a phase that touched no
    /// <c>src/</c> file, and the templates went false where they stood. That is the failure mode
    /// this guard exists for, and it is the one a row-by-row transcription check cannot see: the
    /// theory above compares FS-19's cell to <see cref="ShapeWarnings.Messages"/> and passes
    /// happily while both say the same false thing.
    /// </para>
    /// <para>
    /// The word is refused outright rather than per row, because the argument for refusing it is
    /// not row-specific: FS-19's own Warning-codes section holds that "a true code with a vague
    /// detail is a smaller failure than a precise detail under a false sentence", and a template
    /// that calls a value provisional makes the sharpest precise claim available about it. A future
    /// row with a genuinely unmeasured value has <c>{detail}</c> to carry the arm — which is what
    /// W4207 does for <c>arrow</c>, the one value §5.2 leaves unfitted — or an FS edit that argues
    /// the exception before the template takes it. Same shape, and the same reason, as
    /// <see cref="CfUnevaluatedDetailTests"/>'s outlived claims.
    /// </para>
    /// </remarks>
    private static readonly string[] OutlivedClaims = ["provisional"];

    [Fact]
    public void No_template_calls_a_value_provisional_in_either_document()
    {
        (string Code, string Severity, string Message)[] rows = WarningTable();
        rows.Length.ShouldBeGreaterThan(10);

        foreach ((string code, string _, string message) in rows)
        {
            foreach (string claim in OutlivedClaims)
            {
                // Both documents, because either one alone can carry the word: the FS cell is what
                // a reader of the spec meets, and the registered template is what a reader of the
                // compatibility report meets. The transcription theory makes them equal; it does
                // not make either true.
                message.Contains(claim, StringComparison.OrdinalIgnoreCase).ShouldBeFalse(
                    $"{Fs19}'s {code} row says '{claim}'. FS-19 measured what these rows describe "
                        + "on 2026-12-03; RE-1384 took the word out of all five.");

                Template(code).Contains(claim, StringComparison.OrdinalIgnoreCase).ShouldBeFalse(
                    $"ShapeWarnings' {code} template says '{claim}'. See {Fs19}'s Warning-codes "
                        + "section, which forbids a precise detail under a false sentence.");
            }
        }
    }

    [Fact]
    public void The_severity_column_uses_only_the_names_FS_09_defines()
    {
        foreach ((string code, string severity, string _) in WarningTable())
        {
            severity.ShouldBeOneOf(["error", "warn", "info"], code);
        }
    }

    /// <summary>
    /// The severity half of the transcription: FS-19's column against the severity
    /// <see cref="ShapeWarnings"/> registered for the same code.
    /// </summary>
    /// <remarks>
    /// <b>Read off the registration, not off a warning this suite formatted itself.</b>
    /// <see cref="ReportBuilder.Warn"/> takes the severity from its <em>caller</em> and copies it
    /// onto the sealed row, so a round trip through a builder returns whatever was passed in and
    /// would hold for any value of <c>ShapeWarnings.Rows</c> — including one that flipped W4201 to
    /// <c>info</c>. <c>ShapeWarnings.Severity</c> is the accessor the emitting children of this
    /// front will pass to <c>Warn</c>, so it is the one thing FS-19's column has to agree with, and
    /// the agreement decides an exit code: FS-19's "Warning codes" section gives its <c>warn</c>
    /// rows over an <c>unsupported</c> occurrence to FS-10 §4's exit 2.
    /// </remarks>
    [Fact]
    public void Every_row_the_FS_writes_is_registered_with_the_FS_severity()
    {
        foreach ((string code, string severity, string _) in WarningTable())
        {
            ShapeWarnings.Severity(code).ShouldBe(Severity(severity), code);
        }
    }

    /// <summary>
    /// FS-19's "Warning codes" section, sliced out by heading so no other table in the module can
    /// contribute rows.
    /// </summary>
    private static string WarningCodesSection()
    {
        string document = RepoPaths.Text(Fs19);

        int start = document.IndexOf(WarningCodesHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{WarningCodesHeading}' is gone from {Fs19}");

        int end = document.IndexOf("\n## ", start + WarningCodesHeading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    private static (string Code, string Severity, string Message)[] WarningTable() =>
    [
        .. CodeRow().Matches(WarningCodesSection()).Select(static row => (
            row.Groups["code"].Value,
            row.Groups["severity"].Value,

            // The message cell is a markdown code span in this module's table. The backticks are
            // formatting, not wording.
            row.Groups["message"].Value.Trim('`'))),
    ];

    /// <summary>Every code <see cref="ShapeWarnings"/> declares, in declaration order.</summary>
    private static string[] RegisteredCodes() => RegisteredCodesOf(typeof(ShapeWarnings));

    private static string[] RegisteredCodesOf(Type owner) =>
    [
        .. owner
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!),
    ];

    /// <summary>FS-19's spelling of a severity, as <see cref="WarningSeverity"/>.</summary>
    private static WarningSeverity Severity(string spelling) => spelling switch
    {
        "error" => WarningSeverity.Error,
        "warn" => WarningSeverity.Warn,
        "info" => WarningSeverity.Info,
        _ => throw new InvalidOperationException($"FS-19 spells this severity '{spelling}'."),
    };

    /// <summary>The template <see cref="ShapeWarnings.Messages"/> registered for a code.</summary>
    /// <remarks>
    /// <see cref="WarningMessageTable"/> publishes no reader for a template, so the one route to it
    /// is to format it with markers and read them back — <see cref="Fs03WarningTableTests"/>'s own
    /// route, for its own reason.
    /// </remarks>
    private static string Template(string code)
    {
        object?[] markers = [.. Enumerable.Range(0, 8).Select(static index => (object?)Marker(index))];
        string formatted = ShapeWarnings.Messages.Format(code, markers);

        for (int index = 0; index < markers.Length; index++)
        {
            formatted = formatted.Replace(
                Marker(index),
                "{" + index.ToString(CultureInfo.InvariantCulture) + "}",
                StringComparison.Ordinal);
        }

        return formatted;
    }

    /// <summary>A stand-in for one template argument, chosen so no FS wording can contain it.</summary>
    private static string Marker(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"☃{index}☃");

    /// <summary>Rewrites the FS's named holes as positional ones, in order of appearance.</summary>
    private static string Positional(string message)
    {
        int next = 0;
        return Placeholder().Replace(
            message,
            _ => "{" + next++.ToString(CultureInfo.InvariantCulture) + "}");
    }

    /// <summary>One row of the FS's markdown table: <c>| code | severity | message | when |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*(?<message>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRow();

    /// <summary>Anything that opens a code cell, however the rest of the row is shaped.</summary>
    [GeneratedRegex(@"^\|\s*W[0-9]{4}\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRowStart();

    /// <summary>A named or positional <c>string.Format</c> hole.</summary>
    [GeneratedRegex(@"\{[A-Za-z0-9][A-Za-z0-9]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
