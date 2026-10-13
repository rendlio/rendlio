using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §17 rule 1's scope, audited across every value kind and every section kind this module
/// renders today: which cells layout may replace with <c>#</c>, and which class general alignment
/// reads.
/// </summary>
/// <remarks>
/// <para><b>Why an audit rather than more per-kind tests.</b> <see cref="FormatResult.Class"/> and
/// <see cref="FormatResult.NumericHashEligible"/> are decided at nine separate construction sites
/// across three files — <c>NumberFormatEngine</c>'s six, <c>DateRenderer</c>'s two and
/// <c>ElapsedRenderer</c>'s one, two of them the hash routes §17 rule 1's parenthetical names —
/// each landed by a different child of the FS-02 front against the section of the FS
/// that child was implementing. Every one of those children asserted its own site. Nothing until
/// now read the nine together against §17 rule 1 and §2's class table, which is the only place the
/// answer is stated as one rule: hashing "applies only when <c>NumericHashEligible</c> (class
/// Number or Date, and per §6/§10 the hash-fill cases). Text is never hashed — it clips or spills
/// per FS-03. Booleans are never hashed; errors per OPEN-5 (M1: clip)."</para>
/// <para><b>What this covers, and what it cannot.</b> It is a drift check over what exists, not a
/// completeness certificate. The two section kinds whose rendering is still staged —
/// <see cref="SectionKind.Scientific"/> (§8) and <see cref="SectionKind.Fraction"/> (§9) — have no
/// outputs to audit, and
/// <c>NumberFormatEngineTests.An_unimplemented_rendering_throws_naming_the_section_that_lands_it</c>
/// is what pins that boundary; <see cref="The_audit_covers_every_section_kind_that_renders_today"/>
/// below names them so the scope is in the code rather than in a commit message. The front's
/// closing work item re-audits the whole ledger once those two land.</para>
/// <para><b>OPEN-5 is not settled here and this file must not read as settling it.</b> "Error
/// values in too-narrow columns: hash, clip, or shrink" is unmeasured; §13's "M1 default: clip,
/// never hash" is what ships, and <c>NumericHashEligible = false</c> is the whole of how this
/// module expresses it. If the probe finds Excel hashing an error cell, §13 moves and the error row
/// of the ledger below moves with it.</para>
/// </remarks>
public sealed class HashEligibilityAuditTests
{
    /// <summary>
    /// The ledger: one row per rendering path this module has, with the class and the eligibility
    /// §17 rule 1 and §2 give it. Read as a table — the point is that the whole set is visible at
    /// once, which is what no per-kind test could show.
    /// </summary>
    /// <remarks>
    /// The label is the FS clause the row comes from, and it is the theory's display name, so a
    /// failure names the sentence that was broken rather than a row index.
    /// </remarks>
    public static TheoryData<string, string, ValueClass, bool> Ledger
    {
        get
        {
            var data = new TheoryData<string, string, ValueClass, bool>();

            // §2's Number row through every section kind that renders: §7's plain numeric section,
            // §11's General, §7 step 11's literal-only one, §10's date and §10.5's elapsed. Each is
            // a distinct construction site, and the first three all answer Number/true.
            data.Add("§7 steps 1–10, plain numeric section", "number:0.00", ValueClass.Number, true);
            data.Add("§11 General, asked for by name", "number:General", ValueClass.Number, true);
            data.Add("§7 step 11, literal-only section", "number:\"n/a\"", ValueClass.Number, true);
            data.Add("§3's empty section hides the value", "number0:0;;", ValueClass.Number, true);
            data.Add("§10 date section, §2's biconditional", "number44927:yyyy-mm-dd", ValueClass.Date, true);

            // §2's biconditional reads "a date/elapsed section", so §5's separately spelled Elapsed
            // kind answers Date as well. The sweep below cannot show that — class Number satisfies
            // §17 rule 1 just as well — so the class needs a row of its own.
            data.Add("§10.5 elapsed section, §2's biconditional", "number1.3628125:[h]:mm", ValueClass.Date, true);

            // §17 rule 1's own parenthetical — "and per §6/§10 the hash-fill cases". Both are
            // renderings that ARE a hash fill, and both stay eligible so §17 rule 4 may still
            // narrow them.
            data.Add("§6 step 1.4, no conditional section matched", "number12:[<5]\"low\";[<10]\"mid\"", ValueClass.Number, true);
            data.Add("§10.1 rule 1, negative serial under 1900", "number-1:m/d/yyyy", ValueClass.Date, true);
            data.Add("§10.1 rule 6, serial past 9999-12-31", "number2958466:m/d/yyyy", ValueClass.Date, true);

            // §17 rule 1: "Text is never hashed — it clips or spills per FS-03." Three sites: §12
            // rule 1's verbatim text, §12 rule 2's selected text section, and §12 rule 4's number
            // routed through a text-only code, which §12 calls class Text however numeric its value.
            data.Add("§12 rule 1, text with no text section", "text:0.00", ValueClass.Text, false);
            data.Add("§12 rule 2, selected text section", "text:\"[\"@\"]\"", ValueClass.Text, false);
            data.Add("§12 rule 4, number through a text-only code", "number:\"Qty: \"@", ValueClass.Text, false);

            // §13: "Boolean … Never hash-filled", and the format code is ignored entirely — so a
            // code that would have hashed a number does not hash a boolean either.
            data.Add("§13 boolean, format ignored", "true:0.00", ValueClass.Boolean, false);
            data.Add("§13 boolean under a hashing code", "false:[<5]\"low\";[<10]\"mid\"", ValueClass.Boolean, false);

            // §13's error row and OPEN-5's M1 default: clip, never hash.
            data.Add("§13 error, OPEN-5 M1 clip", "error:0.00", ValueClass.Error, false);
            data.Add("§13 error under a date code", "error:m/d/yyyy", ValueClass.Error, false);

            // §13's blank: empty output, class Blank — "no content" under §17's alignment clause,
            // and nothing for rule 4 to replace.
            data.Add("§13 blank, empty output", "blank:0.00", ValueClass.Blank, false);
            data.Add("§13 blank under a literal-only code", "blank:\"n/a\"", ValueClass.Blank, false);

            return data;
        }
    }

    /// <summary>Every code the sweep below drives, one per section kind and hash route.</summary>
    private static IReadOnlyList<string> SweepCodes =>
    [
        "0.00",
        "General",
        "\"n/a\"",
        "0;;",
        "yyyy-mm-dd",
        "[h]:mm",
        "# ?/?",
        "0.00E+00",
        "[<5]\"low\";[<10]\"mid\"",
        "\"Qty: \"@",
        "0.00;;;\"--\"@\"--\"",
        "[Red]0.0;@",
        "m/d/yyyy",
        "#,##0.0;[Red](#,##0.0)",
    ];

    /// <summary>Every value the sweep below drives each code with — §2's five kinds, plus serials.</summary>
    private static IReadOnlyList<CellValue> SweepValues =>
    [
        CellValue.ForNumber(1234.567),
        CellValue.ForNumber(0),
        CellValue.ForNumber(-1234.567),
        CellValue.ForNumber(-1),
        CellValue.ForNumber(44927),
        CellValue.ForNumber(2_958_466),
        CellValue.ForText("abc"),
        CellValue.ForText(string.Empty),
        CellValue.ForBoolean(true),
        CellValue.ForBoolean(false),
        CellValue.ForError(ExcelError.Div0),
        CellValue.ForError(ExcelError.NA),
        CellValue.Blank,
    ];

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <param name="clause">The FS-02 clause the row comes from.</param>
    /// <param name="spec">The value and the code, as <c>&lt;value&gt;:&lt;code&gt;</c>.</param>
    /// <param name="expectedClass">The class §2 and §12 give it.</param>
    /// <param name="expectedEligible">Whether §17 rule 1 lets layout hash it.</param>
    [Theory]
    [MemberData(nameof(Ledger))]
    public void The_rendering_carries_the_class_and_the_eligibility_FS02_gives_it(
        string clause,
        string spec,
        ValueClass expectedClass,
        bool expectedEligible)
    {
        FormatResult result = Render(spec);

        result.Class.ShouldBe(expectedClass, clause);
        result.NumericHashEligible.ShouldBe(expectedEligible, clause);
    }

    [Fact]
    public void Eligibility_is_exactly_the_Number_and_Date_classes_across_every_path_that_renders()
    {
        // §17 rule 1 states one direction — eligible implies class Number or Date — and §1's
        // `NumericHashEligible` comment states the other: "true for Number/Date renderings". So the
        // two fields are one decision, and asserting the biconditional over a sweep is what catches
        // a site that sets them independently. Driven over the cross product rather than a hand-made
        // list because the failure this guards against is a NEW site, not a known one.
        int audited = 0;
        int staged = 0;
        var engine = new NumberFormatEngine();

        foreach (string code in SweepCodes)
        {
            CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
            foreach (CellValue value in SweepValues)
            {
                FormatResult result;
                try
                {
                    result = engine.Format(value, compiled);
                }
                catch (NotImplementedException)
                {
                    // §8 and §9 land these; the audit's scope note says so and
                    // The_audit_covers_every_section_kind_that_renders_today names them.
                    staged++;
                    continue;
                }

                result.NumericHashEligible.ShouldBe(
                    result.Class is ValueClass.Number or ValueClass.Date,
                    customMessage: $"'{code}' over a {value.Kind} produced class {result.Class} with "
                        + $"NumericHashEligible={result.NumericHashEligible}. FS-02 §17 rule 1 hashes "
                        + "only class Number or Date, and §1 makes every Number/Date rendering "
                        + "eligible — the two are one decision.");
                audited++;
            }
        }

        // Non-vacuity in the direction that can go wrong: a sweep that swallowed everything as
        // staged would pass while asserting nothing at all.
        audited.ShouldBeGreaterThanOrEqualTo(150);
        staged.ShouldBeGreaterThan(0, "§8 and §9 are still staged, so some combination throws.");
    }

    [Fact]
    public void The_audit_covers_every_section_kind_that_renders_today()
    {
        // The scope statement, in the code rather than in a commit message. Six of FS-02 §5's eight
        // section kinds render and are audited above; the other two are staged, and this list is
        // what makes the audit's boundary visible. When §8 or §9 lands, its kind leaves this list
        // and gains a Ledger row; the front's closing work item re-audits the whole set.
        //
        // Elapsed was in `staged` until RE-134 landed §10.5 on the base this branch was rebased
        // onto. It moved here rather than being deleted from the partition: `[h]:mm` is one of
        // SweepCodes, so the sweep above audits Elapsed's outputs against §17 rule 1's
        // biconditional, and the Ledger's §10.5 row pins the class §2's "a date/elapsed section"
        // gives it — which the biconditional alone cannot, Number satisfying it just as well.
        SectionKind[] staged = [SectionKind.Scientific, SectionKind.Fraction];
        SectionKind[] audited =
        [
            SectionKind.Number,
            SectionKind.General,
            SectionKind.LiteralOnly,
            SectionKind.Date,
            SectionKind.Elapsed,
            SectionKind.Text,
        ];

        // Every kind FS-02 §5 declares is in exactly one of the two lists, so a ninth kind added
        // later cannot slip past this audit unnoticed.
        audited.Concat(staged).Order().ShouldBe(Enum.GetValues<SectionKind>().Order());
        audited.Intersect(staged).ShouldBeEmpty();

        var engine = new NumberFormatEngine();
        foreach (SectionKind kind in staged)
        {
            CompiledFormat compiled = engine.Compile(
                StagedCode(kind),
                CultureSpec.EnUs,
                date1904: false,
                Palette);

            compiled.Sections[0].Kind.ShouldBe(kind);
            Should.Throw<NotImplementedException>(
                () => engine.Format(CellValue.ForNumber(1.5), compiled),
                customMessage: kind.ToString());
        }
    }

    [Fact]
    public void A_hashed_rendering_reports_no_fidelity_loss_beyond_the_W_code_that_chose_it()
    {
        // §17 rule 4: "The compat report is unaffected (hashing is faithful Excel behaviour, not a
        // fidelity loss)." That makes SegmentFillResolver.HashFill the one deliberate no-report path
        // in FS-02 — there is no diagnostic on its surface at all — and it makes this the assertion
        // on the engine side: an ordinary numeric rendering that layout may go on to hash carries no
        // diagnostic of its own, so nothing this module emits is about the narrowness of a column.
        FormatResult plain = Render("number:0.00");
        plain.NumericHashEligible.ShouldBeTrue();
        plain.Diagnostics.ShouldBeEmpty();

        // The two hash routes that DO report are reporting their own decision, not rule 4's: §6
        // step 1.4's W2105 is "no conditional section matched" and §10.1 rule 1's W2106 is a
        // negative date. Both would fire in a column of any width.
        Render("number12:[<5]\"low\";[<10]\"mid\"").Diagnostics
            .Select(static entry => entry.Code)
            .ShouldBe([NumberFormatWarnings.NoConditionalSectionMatched]);
        Render("number-1:m/d/yyyy").Diagnostics
            .Select(static entry => entry.Code)
            .ShouldBe([NumberFormatWarnings.NegativeDateUnder1900]);
    }

    [Fact]
    public void The_colour_override_survives_a_rendering_layout_will_replace_with_hashes()
    {
        // §14: the override "lands in FormatResult.ColorOverride; layout writes it into
        // TextRun.rgba, overriding the font colour for the whole cell text (fills and the # hash
        // fill included)", which §17 rule 4 repeats as "ColorOverride still applies". So the colour
        // has to be on the result of a rendering that is about to be replaced — and it is, because
        // rule 4 replaces the segments and nothing else on the result.
        FormatResult coloured = Render("number:[Red]0.00");

        coloured.ColorOverride.ShouldBe(0xFF0000FFu);
        coloured.NumericHashEligible.ShouldBeTrue();

        // And on the §10.1 hash route, where the section IS selected, so §14 has one to take.
        Render("number-1:[Blue]m/d/yyyy").ColorOverride.ShouldBe(0x0000FFFFu);
    }

    /// <summary>A section of the named kind, spelled the way §4 spells it.</summary>
    private static string StagedCode(SectionKind kind) => kind switch
    {
        SectionKind.Scientific => "0.00E+00",
        SectionKind.Fraction => "# ?/?",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a staged kind."),
    };

    /// <summary>
    /// Renders one ledger row. The spec is <c>&lt;value&gt;:&lt;code&gt;</c>, so a row reads as one
    /// line and the code — which routinely carries a <c>;</c> — keeps its own punctuation.
    /// </summary>
    private static FormatResult Render(string spec)
    {
        int split = spec.IndexOf(':', StringComparison.Ordinal);
        string value = spec[..split];
        string code = spec[(split + 1)..];

        var engine = new NumberFormatEngine();
        return engine.Format(
            Cell(value),
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));
    }

    private static CellValue Cell(string value) => value switch
    {
        "number" => CellValue.ForNumber(1234.567),
        "text" => CellValue.ForText("abc"),
        "true" => CellValue.ForBoolean(true),
        "false" => CellValue.ForBoolean(false),
        "error" => CellValue.ForError(ExcelError.Div0),
        "blank" => CellValue.Blank,
        _ => CellValue.ForNumber(
            double.Parse(value["number".Length..], System.Globalization.CultureInfo.InvariantCulture)),
    };
}
