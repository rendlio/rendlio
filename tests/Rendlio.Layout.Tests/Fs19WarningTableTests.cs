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
/// <b>The severity-of-an-emitted-code half lives in <c>ShapeRenderFixtureTests</c>, not here.</b>
/// RE-1228 wrote FS-19, its registry rows and its five fixtures and rendered nothing; RE-1162 phase
/// 4a gave every row but W4208 and W4209 an emit site and phase 5 gave those two §7's, and the drives
/// are over the five committed workbooks, where a raised row can be counted against the rule that
/// raised it. What this class holds instead is the transcription and the two things only the document can
/// settle: <c>ShapeWarnings.Severity</c> and <c>ShapeWarnings.Cadence</c>, the two accessors an
/// emitter reads, asserted against FS-19's own columns. Neither is asserted through a warning this
/// suite formatted for itself — a severity round-tripped through <see cref="ReportBuilder"/> is the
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

    /// <summary>What every member of §11's <c>approximated: {detail}</c> family ends with.</summary>
    private const string FamilyTail = "approximated: {detail}";

    /// <summary>The sentence that opens the paragraph arguing that family, as §11 writes it.</summary>
    private const string FamilyArgument = "` codes are split by";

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
            foreach ((string code, string _, string message, string _) in WarningTable())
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
        (string Code, string Severity, string Message, string When)[] rows = WarningTable();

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
        (string Code, string Severity, string Message, string When)[] rows = WarningTable();
        rows.Length.ShouldBeGreaterThan(10);

        foreach ((string code, string _, string message, string _) in rows)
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

    /// <summary>
    /// The paragraph under the table argues its <c>approximated: {detail}</c> family by counting
    /// it. Counted here off the rows themselves, in both documents, rather than read and believed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The cardinal moved from <em>three</em> to <em>four</em> when RE-1384 rewrote W4207 into the
    /// family, and nothing in the tree noticed either value. That is the ordinary way this
    /// paragraph goes false: it is not edited when a row is, because the row and the sentence are
    /// twelve lines apart and only the row is pinned. The sentence is load-bearing — it is the
    /// argument for why this module spends four codes on one shape of deviation instead of one, so
    /// a reader who finds it disagreeing with the table cannot tell which of the two is the
    /// mistake.
    /// </para>
    /// <para>
    /// <b>Both cardinals in it are checked, because the half-edit is the likely one</b> — a fifth
    /// code joins, the opening sentence moves and the restatement two lines down does not. And both
    /// documents are counted, for the reason
    /// <see cref="No_template_calls_a_value_provisional_in_either_document"/> gives: the theory
    /// above makes FS-19's cell and <see cref="ShapeWarnings.Messages"/> equal, which is not the
    /// same as either agreeing with the prose that describes them.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_paragraph_that_splits_the_approximated_detail_family_counts_the_rows_it_argues_over()
    {
        string paragraph = FamilyParagraph();

        string[] familyInFs =
        [
            .. WarningTable()
                .Where(static row => row.Message.Contains(FamilyTail, StringComparison.Ordinal))
                .Select(static row => row.Code),
        ];

        // The registered side, found by its own shape rather than by transcribing the list above:
        // the FS writes a named hole and ShapeWarnings a positional one, so the family is the
        // templates whose last thing is a detail hole behind that word.
        string[] familyInCode =
            [.. RegisteredCodes().Where(static code => DetailTail().IsMatch(Template(code)))];

        familyInFs.Length.ShouldBeGreaterThan(1, $"{Fs19} states a family of more than one row");
        familyInFs.ShouldBe(familyInCode, $"{Fs19}'s family and ShapeWarnings' have parted");

        // In FS order, so a fifth code inserted in the middle is visible as one. The paragraph
        // walks the family in the table's order and gives each its own first word.
        string[] named = [.. CodeMention().Matches(paragraph).Select(static hit => hit.Value).Distinct(StringComparer.Ordinal)];
        named.ShouldBe(familyInFs, $"{Fs19}'s paragraph names a different set than its table holds");

        Cardinal(FamilyOpeningCardinal(), paragraph).ShouldBe(familyInFs.Length, Fs19);
        Cardinal(FamilyRestatedCardinal(), paragraph).ShouldBe(familyInFs.Length, Fs19);
    }

    [Fact]
    public void The_severity_column_uses_only_the_names_FS_09_defines()
    {
        foreach ((string code, string severity, string _, string _) in WarningTable())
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
        foreach ((string code, string severity, string _, string _) in WarningTable())
        {
            ShapeWarnings.Severity(code).ShouldBe(Severity(severity), code);
        }
    }

    /// <summary>
    /// The cadence half of the transcription: FS-19's <em>When</em> column against the cadence
    /// <see cref="ShapeWarnings"/> registered for the same code.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This column decides what a report says about a group.</b> A painter plans one anchored
    /// frame and walks every shape under it, so a group holding two shadowed members reaches §6's
    /// rule twice; <c>ShapeWarnings.Cadence</c> is what turns the second reach into no second row,
    /// and FS-19's column is the only thing that says which rows work that way. Without this
    /// assertion the two can part exactly as the severity column and <c>Severity</c> could — silently,
    /// and visibly only in a report nobody is diffing.
    /// </para>
    /// <para>
    /// <b>The third value is read out of the document too.</b> FS-19's column states a cadence for
    /// most rows and states none for the rest, and its Warning-codes section resolves the silence: a
    /// row that states no cadence carries an <c>{objectId}</c> and is raised at the object its
    /// sentence names. So the parse below has three arms and the test beneath it holds the document
    /// to the second half of that sentence — a cadence-less row whose template names no object would
    /// leave the rule with nothing to mean.
    /// </para>
    /// </remarks>
    [Fact]
    public void Every_row_the_FS_writes_is_registered_with_the_FS_cadence()
    {
        foreach ((string code, string _, string _, string when) in WarningTable())
        {
            ShapeWarnings.Cadence(code).ShouldBe(Cadence(when), $"{code}: '{when}'");
        }
    }

    /// <summary>
    /// FS-19's rule for a row whose <em>When</em> column states no cadence: it names its object.
    /// </summary>
    /// <remarks>
    /// The rule is the Warning-codes section's, and it is what lets the parse above treat silence as
    /// a value rather than as a gap. A row stating neither a cadence nor an <c>{objectId}</c> would
    /// be a row nothing in either document places: not per frame, not per sheet, and with no object
    /// in its sentence to be raised at. Asserted over FS-19's own message cell, because the FS is
    /// where the hole is written by name.
    /// </remarks>
    [Fact]
    public void A_row_that_states_no_cadence_names_the_object_it_is_raised_at()
    {
        (string Code, string Severity, string Message, string When)[] rows = WarningTable();
        rows.Length.ShouldBeGreaterThan(10);

        string[] silent =
        [
            .. rows.Where(static row => Cadence(row.When) == ShapeWarningCadence.PerObject)
                .Select(static row => row.Code),
        ];

        silent.Length.ShouldBeGreaterThan(0, $"{Fs19} states a cadence for every row");

        foreach ((string code, string _, string message, string _) in rows)
        {
            if (!silent.Contains(code, StringComparer.Ordinal))
            {
                continue;
            }

            message.ShouldContain(
                ObjectHole,
                Case.Sensitive,
                $"{Fs19}'s {code} row states no cadence, so its template must carry {ObjectHole} — "
                    + "the Warning-codes section raises such a row at the object its sentence names.");
        }

        // And the paragraph that states the rule lists the class, in the table's order. Counted off
        // the table rather than read, for the reason the family paragraph below is: a prose
        // enumeration twelve lines from the rows it enumerates is not edited when a row is, and
        // this project has already lost that paragraph's cardinal once.
        string[] named =
        [
            .. CodeMention().Matches(CadenceParagraph())
                .Select(static hit => hit.Value)
                .Distinct(StringComparer.Ordinal),
        ];

        named.ShouldBe(silent, $"{Fs19}'s cadence paragraph names a different class than its table holds");
    }

    /// <summary>The phrase the Warning-codes section's cadence-less-row paragraph opens with.</summary>
    private const string CadenceRule = "A row that states no cadence carries";

    /// <summary>That paragraph, sliced out of the section by its opening phrase.</summary>
    /// <remarks>
    /// Same shape, and the same reason, as <see cref="FamilyParagraph"/>: found by its own words so
    /// that a rewrite past recognition reds here instead of leaving the assertion above with nothing
    /// to disagree with. The comparison is against the paragraph's <em>whole</em> mention set, which
    /// is why W4213 and W4214 — which carry an <c>{objectId}</c> and a cadence both — are stated in
    /// a paragraph of their own below it rather than in a closing sentence of this one. That is not
    /// the test bending the document: the two are a different claim, and a reader looking up why a
    /// row with both is not a contradiction should not have to find it inside the rule for rows
    /// with neither.
    /// </remarks>
    private static string CadenceParagraph()
    {
        string[] paragraphs = WarningCodesSection()
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries);

        string[] stating =
            [.. paragraphs.Where(static text => text.Contains(CadenceRule, StringComparison.Ordinal))];

        stating.Length.ShouldBe(
            1,
            $"{Fs19}'s Warning-codes section should hold exactly one '{CadenceRule}' paragraph");

        return stating[0];
    }

    /// <summary>The hole FS-19 writes for the object a cadence-less row is raised at.</summary>
    private const string ObjectHole = "{objectId}";

    /// <summary>FS-19's <em>When</em> cell as a cadence.</summary>
    /// <remarks>
    /// Two phrasings and a default, which is exactly what the column holds: "per frame", "once per
    /// sheet", and silence. The silence is not a gap — the Warning-codes section states what it
    /// means, and <see cref="A_row_that_states_no_cadence_names_the_object_it_is_raised_at"/> holds
    /// the table to the half of that sentence a parse cannot check for itself.
    /// </remarks>
    private static ShapeWarningCadence Cadence(string when)
    {
        if (when.Contains("once per sheet", StringComparison.Ordinal))
        {
            return ShapeWarningCadence.PerSheet;
        }

        return when.Contains("per frame", StringComparison.Ordinal)
            ? ShapeWarningCadence.PerFrame
            : ShapeWarningCadence.PerObject;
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

    /// <summary>
    /// The one paragraph of §11 that argues the <c>approximated: {detail}</c> family, sliced out of
    /// the section by the phrase it opens with.
    /// </summary>
    /// <remarks>
    /// Found by its own words rather than by position, because it has already moved once — RE-1384
    /// pushed a second paragraph in beneath it. The single-match assertion is what keeps this
    /// honest: a paragraph that was re-worded past recognition fails here rather than leaving the
    /// counts below with nothing to disagree with.
    /// </remarks>
    private static string FamilyParagraph()
    {
        // Newlines normalised first: the paragraph break is the unit being sliced on, and a
        // checkout that delivered CRLF would otherwise hand back the whole section as one.
        string[] paragraphs = WarningCodesSection()
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries);

        string[] arguing =
            [.. paragraphs.Where(static text => text.Contains(FamilyTail + FamilyArgument, StringComparison.Ordinal))];

        arguing.Length.ShouldBe(
            1,
            $"{Fs19}'s Warning-codes section should hold exactly one '{FamilyTail}{FamilyArgument}' paragraph");

        return arguing[0];
    }

    /// <summary>The integer one of §11's spelled-out cardinals names.</summary>
    private static int Cardinal(Regex phrasing, string paragraph)
    {
        Match hit = phrasing.Match(paragraph);
        hit.Success.ShouldBeTrue($"{Fs19}'s family paragraph no longer states '{phrasing}'");

        string word = hit.Groups["count"].Value;
        int value = Array.IndexOf(NumberWords, word);
        value.ShouldBeGreaterThanOrEqualTo(0, $"{Fs19} spells a cardinal '{word}' this test cannot read");

        return value;
    }

    /// <summary>
    /// Cardinals as §11 writes them. The document argues in words and the table counts in rows, so
    /// one of the two has to be translated to compare them; doing it here keeps every number in the
    /// assertion read out of the document rather than typed into it.
    /// </summary>
    /// <remarks>
    /// The list runs well past the four this family currently holds, and that headroom is the
    /// point — the same argument, and the same list, as <see cref="Rfc0003PointerTests"/>'s. A list
    /// ending at the present value would red on the very edit the guard invites, a fifth code added
    /// with the sentence moved to match. Ending it here reds on a count the translation genuinely
    /// cannot express instead.
    /// </remarks>
    private static readonly string[] NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six",
        "seven", "eight", "nine", "ten", "eleven", "twelve",
    ];

    private static (string Code, string Severity, string Message, string When)[] WarningTable() =>
    [
        .. CodeRow().Matches(WarningCodesSection()).Select(static row => (
            row.Groups["code"].Value,
            row.Groups["severity"].Value,

            // The message cell is a markdown code span in this module's table. The backticks are
            // formatting, not wording.
            row.Groups["message"].Value.Trim('`'),
            row.Groups["when"].Value)),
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
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*(?<message>[^|]*?)\s*\|\s*(?<when>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRow();

    /// <summary>Anything that opens a code cell, however the rest of the row is shaped.</summary>
    [GeneratedRegex(@"^\|\s*W[0-9]{4}\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRowStart();

    /// <summary>A named or positional <c>string.Format</c> hole.</summary>
    [GeneratedRegex(@"\{[A-Za-z0-9][A-Za-z0-9]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    /// <summary>A registered template whose last thing is the family's detail hole.</summary>
    [GeneratedRegex(@"approximated: \{[0-9]+\}$", RegexOptions.CultureInvariant)]
    private static partial Regex DetailTail();

    /// <summary>Any warning code the family paragraph names.</summary>
    [GeneratedRegex(@"\bW[0-9]{4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex CodeMention();

    /// <summary>§11's cardinal where the family paragraph opens on it.</summary>
    [GeneratedRegex(
        @"\*\*The (?<count>[a-z]+) `approximated: \{detail\}` codes\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex FamilyOpeningCardinal();

    /// <summary>The same cardinal where the paragraph restates it two sentences later.</summary>
    [GeneratedRegex(
        @"\bany of the (?<count>[a-z]+) without taking the others\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex FamilyRestatedCardinal();
}
