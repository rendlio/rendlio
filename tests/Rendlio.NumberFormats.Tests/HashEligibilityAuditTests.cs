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
/// completeness certificate. Every one of FS-02 §5's eight section kinds renders today:
/// <see cref="SectionKind.Scientific"/> (§8) and <see cref="SectionKind.Fraction"/> (§9) were the
/// last two staged, and RE-132 landed them on the base this branch was rebased onto — which also
/// removed the engine test this paragraph used to cite for the boundary, there being no staged
/// rendering left for it to pin. So the staged list in
/// <see cref="The_audit_covers_every_section_kind_that_renders_today"/> is empty and every kind
/// has a Ledger row. What the audit still cannot do is certify completeness: it reads the sites
/// this module constructs, and the front's closing work item re-audits the whole ledger.</para>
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
    /// Typed rather than written straight into <see cref="Ledger"/> so that
    /// <see cref="Every_section_kind_that_renders_today_has_a_Ledger_row_naming_it"/> can read the
    /// codes back without indexing into theory columns.
    /// </remarks>
    private static IReadOnlyList<LedgerRow> Rows { get; } =
    [
        // §2's Number row through every section kind that renders: §7's plain numeric section,
        // §11's General, §7 step 11's literal-only one, §8's scientific, §9's fraction, §10's
        // date and §10.5's elapsed. Each is a distinct construction site, and the first three all
        // answer Number/true.
        new("§7 steps 1–10, plain numeric section", "number:0.00", ValueClass.Number, true),
        new("§11 General, asked for by name", "number:General", ValueClass.Number, true),
        new("§7 step 11, literal-only section", "number:\"n/a\"", ValueClass.Number, true),
        new("§3's empty section hides the value", "number0:0;;", ValueClass.Number, true),

        // §8 and §9 came in with RE-132 through the numeric construction site above rather than
        // bringing their own, so what these two rows add is §2's biconditional read the other way:
        // "a Number becomes class Date iff the applied section is a date/elapsed section", and
        // neither of these is one. Both stay class Number, and §17 rule 1 therefore hashes both.
        new("§8 scientific section, §2's biconditional", "number:0.00E+00", ValueClass.Number, true),
        new("§9 fraction section, §2's biconditional", "number:# ?/?", ValueClass.Number, true),

        new("§10 date section, §2's biconditional", "number44927:yyyy-mm-dd", ValueClass.Date, true),

        // §2's biconditional reads "a date/elapsed section", so §5's separately spelled Elapsed
        // kind answers Date as well. The sweep below cannot show that — class Number satisfies
        // §17 rule 1 just as well — so the class needs a row of its own.
        new("§10.5 elapsed section, §2's biconditional", "number1.3628125:[h]:mm", ValueClass.Date, true),

        // §17 rule 1's own parenthetical — "and per §6/§10 the hash-fill cases". Both are
        // renderings that ARE a hash fill, and both stay eligible so §17 rule 4 may still
        // narrow them.
        new("§6 step 1.4, no conditional section matched", "number12:[<5]\"low\";[<10]\"mid\"", ValueClass.Number, true),
        new("§10.1 rule 1, negative serial under 1900", "number-1:m/d/yyyy", ValueClass.Date, true),
        new("§10.1 rule 6, serial past 9999-12-31", "number2958466:m/d/yyyy", ValueClass.Date, true),

        // §17 rule 1: "Text is never hashed — it clips or spills per FS-03." Three sites: §12
        // rule 1's verbatim text, §12 rule 2's selected text section, and §12 rule 4's number
        // routed through a text-only code, which §12 calls class Text however numeric its value.
        new("§12 rule 1, text with no text section", "text:0.00", ValueClass.Text, false),
        new("§12 rule 2, selected text section", "text:\"[\"@\"]\"", ValueClass.Text, false),
        new("§12 rule 4, number through a text-only code", "number:\"Qty: \"@", ValueClass.Text, false),

        // §13: "Boolean … Never hash-filled", and the format code is ignored entirely — so a
        // code that would have hashed a number does not hash a boolean either.
        new("§13 boolean, format ignored", "true:0.00", ValueClass.Boolean, false),
        new("§13 boolean under a hashing code", "false:[<5]\"low\";[<10]\"mid\"", ValueClass.Boolean, false),

        // §13's error row and OPEN-5's M1 default: clip, never hash.
        new("§13 error, OPEN-5 M1 clip", "error:0.00", ValueClass.Error, false),
        new("§13 error under a date code", "error:m/d/yyyy", ValueClass.Error, false),

        // §13's blank: empty output, class Blank — "no content" under §17's alignment clause,
        // and nothing for rule 4 to replace.
        new("§13 blank, empty output", "blank:0.00", ValueClass.Blank, false),
        new("§13 blank under a literal-only code", "blank:\"n/a\"", ValueClass.Blank, false),
    ];

    /// <summary>The <see cref="Rows"/>, as theory data.</summary>
    /// <remarks>
    /// The label is the FS clause the row comes from, and it is the theory's display name, so a
    /// failure names the sentence that was broken rather than a row index.
    /// </remarks>
    public static TheoryData<string, string, ValueClass, bool> Ledger
    {
        get
        {
            var data = new TheoryData<string, string, ValueClass, bool>();
            foreach (LedgerRow row in Rows)
            {
                data.Add(row.Clause, row.Spec, row.Class, row.Eligible);
            }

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
        var engine = new NumberFormatEngine();

        foreach (string code in SweepCodes)
        {
            CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
            foreach (CellValue value in SweepValues)
            {
                // Nothing is skipped any more. This used to swallow a NotImplementedException
                // and count it as staged, which was the one way the sweep could pass while
                // asserting almost nothing; §8 and §9 landing removed the last kind that threw, so
                // a throw here is a failure now and is meant to be.
                FormatResult result = engine.Format(value, compiled);

                result.NumericHashEligible.ShouldBe(
                    result.Class is ValueClass.Number or ValueClass.Date,
                    customMessage: $"'{code}' over a {value.Kind} produced class {result.Class} with "
                        + $"NumericHashEligible={result.NumericHashEligible}. FS-02 §17 rule 1 hashes "
                        + "only class Number or Date, and §1 makes every Number/Date rendering "
                        + "eligible — the two are one decision.");
                audited++;
            }
        }

        // Non-vacuity, and an equality rather than a floor now that the sweep cannot skip a
        // combination: the count that proves it ran is the whole cross product, and written this
        // way it stays right as either list grows.
        audited.ShouldBe(SweepCodes.Count * SweepValues.Count);
    }

    [Fact]
    public void The_audit_covers_every_section_kind_that_renders_today()
    {
        // The scope statement, in the code rather than in a commit message. All eight of FS-02
        // §5's section kinds render and are audited above, so `staged` is empty. Scientific and
        // Fraction were the last two in it, and RE-132 landed §8 and §9 on the base this branch
        // was rebased onto — a base after RE-134's §10.5 had moved Elapsed the same way. Each
        // moved here rather than being deleted from the partition: every kind's representative
        // code is among SweepCodes, so the sweep above reads its outputs against §17 rule 1's
        // biconditional, and the Ledger's row pins the class the biconditional alone cannot —
        // Number satisfies it as well as Date does.
        //
        // The empty list stays rather than going with them. It is one half of a partition over
        // SectionKind, and the assertion below is what a ninth kind added later fails, being in
        // neither. The front's closing work item re-audits the whole set.
        SectionKind[] staged = [];
        SectionKind[] audited =
        [
            SectionKind.Number,
            SectionKind.General,
            SectionKind.LiteralOnly,
            SectionKind.Scientific,
            SectionKind.Fraction,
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
                CodeOf(kind),
                CultureSpec.EnUs,
                date1904: false,
                Palette);

            compiled.Sections[0].Kind.ShouldBe(kind);
            Should.Throw<NotImplementedException>(
                () => engine.Format(CellValue.ForNumber(1.5), compiled),
                customMessage: kind.ToString());
        }

        // The same partition in the other direction, which is the one that was open. `staged` is
        // held against the engine by the loop above; `audited` was only a list, so a kind moved
        // here early — in anticipation of §8 or §9, the way Elapsed was moved once §10.5 really
        // had landed — would make this file's scope note claim coverage the audit does not have.
        // That is the one thing this child is told not to do, and RE-139's closing re-audit reads
        // this note, so the list is stated to the engine and not only to a reader.
        foreach (SectionKind kind in audited)
        {
            CompiledFormat compiled = engine.Compile(
                CodeOf(kind),
                CultureSpec.EnUs,
                date1904: false,
                Palette);

            compiled.Sections[0].Kind.ShouldBe(kind);
            Should.NotThrow(
                () => engine.Format(CellValue.ForNumber(1.5), compiled),
                customMessage: $"FS-02 §5's {kind} sections are named audited above, so this file "
                    + $"claims their outputs are read against §17 rule 1 — and '{CodeOf(kind)}' is "
                    + "one of them. A kind whose rendering still throws belongs in `staged`.");
        }
    }

    [Fact]
    public void Every_section_kind_that_renders_today_has_a_Ledger_row_naming_it()
    {
        // The other half of the protocol the test above states in words — a kind that leaves the
        // staged list "gains a Ledger row" — which until now nothing enforced. The omission is not
        // hypothetical: RE-134 landed §10.5 on the base this branch was rebased onto, Elapsed left
        // `staged` in one commit and its Ledger row arrived in the next, and only the row pins the
        // class — the sweep's biconditional is satisfied by class Number just as well.
        //
        // Derived from the engine rather than from that test's two lists, so this is a second
        // opinion on the partition and not a restatement of it: a kind renders when Format does not
        // throw for its representative code, and it is covered when some Ledger row compiles to a
        // program carrying a section of that kind.
        var engine = new NumberFormatEngine();

        HashSet<SectionKind> covered = [];
        foreach (LedgerRow row in Rows)
        {
            foreach (FormatSection section in Compile(engine, row.Spec).Sections)
            {
                covered.Add(section.Kind);
            }
        }

        int renders = 0;
        foreach (SectionKind kind in Enum.GetValues<SectionKind>())
        {
            CompiledFormat compiled = engine.Compile(
                CodeOf(kind),
                CultureSpec.EnUs,
                date1904: false,
                Palette);

            compiled.Sections[0].Kind.ShouldBe(kind);

            Exception? thrown = Record.Exception(
                () => engine.Format(CellValue.ForNumber(1.5), compiled));
            if (thrown is NotImplementedException)
            {
                // Staged, so no row is owed — the test above is what holds that boundary. Stated
                // one-directionally on purpose: "renders implies a row" is the protocol, and the
                // converse would red-flag a row whose code merely carries a staged section
                // somewhere without selecting it. Unreachable since §8 and §9 landed, and kept
                // for the next kind FS-02 stages rather than deleted: the protocol is the test.
                continue;
            }

            thrown.ShouldBeNull(kind.ToString());
            covered.ShouldContain(
                kind,
                customMessage: $"FS-02 §5's {kind} sections render, so the Ledger owes them a row "
                    + $"stating the class and the eligibility §17 rule 1 and §2 give one. A code "
                    + $"carrying a {kind} section — '{CodeOf(kind)}' is one — is what a row needs.");
            renders++;
        }

        // Non-vacuity, and a floor rather than an equality: §8's and §9's landing has raised it
        // from six to eight, and making a ninth kind land here as well would duplicate the
        // partition tripwire above rather than add one.
        renders.ShouldBeGreaterThanOrEqualTo(8);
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
    /// <remarks>
    /// One representative per kind rather than per <em>staged</em> kind, because both tests that
    /// reach §5's kinds by name need one — and each asserts <c>Sections[0].Kind</c> before using it,
    /// so a representative that stopped being of its kind fails rather than misdirects.
    /// </remarks>
    /// <param name="kind">§5's section kind.</param>
    /// <returns>A format code whose first section is of that kind.</returns>
    private static string CodeOf(SectionKind kind) => kind switch
    {
        SectionKind.Number => "0.00",
        SectionKind.Scientific => "0.00E+00",
        SectionKind.Fraction => "# ?/?",
        SectionKind.Date => "yyyy-mm-dd",
        SectionKind.Elapsed => "[h]:mm",
        SectionKind.Text => "@",
        SectionKind.General => "General",
        SectionKind.LiteralOnly => "\"n/a\"",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not one of FS-02 §5's kinds."),
    };

    /// <summary>
    /// Renders one ledger row. The spec is <c>&lt;value&gt;:&lt;code&gt;</c>, so a row reads as one
    /// line and the code — which routinely carries a <c>;</c> — keeps its own punctuation.
    /// </summary>
    private static FormatResult Render(string spec)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(Cell(spec[..Split(spec)]), Compile(engine, spec));
    }

    /// <summary>A row's code, compiled the way <see cref="Render"/> compiles it.</summary>
    /// <param name="engine">The engine, so a caller compiling several rows reuses one.</param>
    /// <param name="spec">The row's <c>&lt;value&gt;:&lt;code&gt;</c>.</param>
    /// <returns>The compiled program.</returns>
    private static CompiledFormat Compile(NumberFormatEngine engine, string spec) =>
        engine.Compile(spec[(Split(spec) + 1)..], CultureSpec.EnUs, date1904: false, Palette);

    /// <summary>Where a spec's value ends and its code begins.</summary>
    private static int Split(string spec) => spec.IndexOf(':', StringComparison.Ordinal);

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

    /// <summary>One row of the <see cref="Rows"/> ledger.</summary>
    /// <param name="Clause">The FS-02 clause the row comes from, and the theory's display name.</param>
    /// <param name="Spec">The value and the code, as <c>&lt;value&gt;:&lt;code&gt;</c>.</param>
    /// <param name="Class">The class §2 and §12 give it.</param>
    /// <param name="Eligible">Whether §17 rule 1 lets layout hash it.</param>
    private sealed record LedgerRow(string Clause, string Spec, ValueClass Class, bool Eligible);
}
