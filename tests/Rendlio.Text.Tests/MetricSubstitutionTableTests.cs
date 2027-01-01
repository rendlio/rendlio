using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §3's metric-substitution table — the eleven rows, the comparison rule that reaches them,
/// and what each one reports when it fires.
/// </summary>
/// <remarks>
/// <para>
/// The rows are read out of <c>docs/FS/FS-06-fonts-text.md</c> rather than restated here, the way
/// <see cref="TextWarningsTests"/> reads the warning table. §3 is normative and short, and its
/// failure mode is not a wrong line of code — it is a row that quietly stops matching the FS: an
/// alias added because a workbook wanted one, a reason softened, a substitute repointed. A test
/// that restated the eleven rows would agree with itself about all of that. This one reddens — and
/// did: ADR-018 repointed five rows and added three, and every one of those moves had to be written
/// in the FS before it could be written here.
/// </para>
/// <para>
/// FS-06's hard rule is that a mapping the FS does not state is an FS change and not a code change,
/// so "no more, no fewer" is asserted in both directions: every FS row is in the table, and every
/// table row is in the FS.
/// </para>
/// </remarks>
public sealed partial class MetricSubstitutionTableTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    private const string TableHeading = "## 3. Metric-substitution table";

    /// <summary>
    /// The annotation §3 writes on the rows whose style rule is the whole story. It is not part of
    /// the family name: it says FS-06 §1's style rule applies, which
    /// <see cref="Every_row_honours_the_requested_style_within_the_substitute_family"/> pins for
    /// every row rather than only for the ones that spell it.
    /// </summary>
    private const string MatchingStyle = " (matching style)";

    /// <summary>
    /// The annotation §3 writes on the two rows whose requested family is a heavier <em>named
    /// weight</em> — Arial Black and Segoe UI Semibold. Also not part of the family name: it says
    /// the substitute is taken at the bold face whatever weight the request carried, which is
    /// <see cref="MetricSubstitutionRow.SubstituteAtBold"/>.
    /// </summary>
    private const string NearestWeight = " (at the nearest weight)";

    [Fact]
    public void The_table_is_exactly_the_rows_FS_06_publishes()
    {
        // Eleven, in the FS's order, and identical cell by cell. Order is asserted because the table
        // is a published contract a reviewer diffs against the FS one line at a time. Compared as
        // rendered lines rather than as tuples so that a mismatch prints the two rows that differ —
        // and because ImmutableArray<string> equality is reference equality over the backing array,
        // which would make every comparison of two equal row sets fail.
        MetricSubstitutionTable.Rows
            .Select(static row => Describe(
                row.RequestedFamilies, row.UsedFamily, row.Reason, row.SubstituteAtBold))
            .ShouldBe(DocumentedRows()
                .Select(static row => Describe(
                    row.RequestedFamilies, row.UsedFamily, row.Reason, row.SubstituteAtBold)));
    }

    /// <summary>One row as one line, in FS-06 §3's own vocabulary.</summary>
    /// <param name="requestedFamilies">The families the row answers.</param>
    /// <param name="usedFamily">The family used instead.</param>
    /// <param name="reason">Why.</param>
    /// <param name="substituteAtBold">Whether the row is a nearest-weight one.</param>
    /// <returns>The line.</returns>
    private static string Describe(
        ImmutableArray<string> requestedFamilies,
        string usedFamily,
        FontSubstitutionReason reason,
        bool substituteAtBold) =>
        $"{string.Join(", ", requestedFamilies)} -> {usedFamily}"
        + $"{(substituteAtBold ? " bold" : string.Empty)} ({reason.ToToken()})";

    [Fact]
    public void The_FS_still_publishes_eleven_rows()
    {
        // The control for the test above, which would pass just as happily against an FS section
        // this parser had stopped finding rows in.
        DocumentedRows().Count.ShouldBe(11);
    }

    [Fact]
    public void Every_row_maps_its_families_to_the_family_and_reason_FS_06_gives_it()
    {
        foreach (DocumentedRow row in DocumentedRows())
        {
            foreach (string requested in row.RequestedFamilies)
            {
                MetricSubstitution mapped = MetricSubstitutionTable.Instance.Map(requested)
                    .ShouldNotBeNull(requested);
                mapped.UsedFamily.ShouldBe(row.UsedFamily, requested);
                mapped.Reason.ShouldBe(row.Reason, requested);
                mapped.SubstituteAtBold.ShouldBe(row.SubstituteAtBold, requested);
            }
        }
    }

    [Fact]
    public void Every_row_resolves_end_to_end_with_the_warning_and_status_FS_06_gives_it()
    {
        foreach (DocumentedRow row in DocumentedRows())
        {
            foreach (string requested in row.RequestedFamilies)
            {
                // A fresh conversion per family: the once-per-(family, reason) dedup is one
                // resolver's, so sharing one here would hide a second row's warning behind the
                // first's only when they happened to share a reason.
                var run = new ResolverRun(TestOptions.Default);

                ResolvedFont resolved = run.Resolve(requested);

                resolved.Source.ShouldBe(FontSource.MetricSubstitute, requested);
                resolved.UsedFamily.ShouldBe(row.UsedFamily, requested);
                resolved.SubstitutionReason.ShouldBe(row.Reason.ToToken(), requested);

                // The substitution row FS-06 §1's reporting contract owes, and nothing else.
                run.Report.Fonts.Substitutions.ShouldBe(
                    [new FontSubstitution(requested, row.UsedFamily, row.Reason)],
                    requested);

                // §3's Warning column: the code and the severity in its parentheses.
                ReportWarning warning = run.Report.Warnings.ShouldHaveSingleItem();
                warning.Code.ShouldBe(row.WarningCode, requested);
                warning.Severity.ShouldBe(row.Severity, requested);
                warning.Location.ShouldBe(TestLocations.Cell);

                // §3's "Compat status of affected text" column, on §3's own feature id.
                FeatureEntry entry = run.Feature(Features.F_TXT_MetricSubst, row.Status)
                    .ShouldNotBeNull(requested);
                entry.Count.ShouldBe(1);
                entry.Locations.ShouldBe([TestLocations.Cell]);
                entry.Detail.ShouldNotBeNullOrWhiteSpace();

                // FS-06 §1 gives fonts.missing[] to families "resolved only by step 5/6". Step 4
                // found a substitute — including for the four missing-default rows, whose reason
                // describes the request and not the chain.
                run.Report.Fonts.Missing.ShouldBeEmpty(requested);
            }
        }
    }

    [Fact]
    public void A_step_4_hit_records_the_pipelines_id_and_section_3s_and_nothing_else()
    {
        // The whole features[] block for one substitution, so the id → status mapping is a thing a
        // reader can check rather than infer: FS-06 §1's pipeline substituted (F-TXT-resolution)
        // and FS-06 §3's table is what decided (F-TXT-metric-subst). Two ids because they are two
        // claims — a report that carried only the first could not say whether the substitute was
        // the published one or the last resort. Both `rendered`, because Calibri takes a
        // `metric-substitute` row and §3.1 grades that class on the geometry it leaves alone; the
        // Aptos arm below is the same block for a row on the other side of the split.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(TextFixtures.CalibriFamily);

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Rendered),
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void A_step_4_hit_on_a_row_that_moves_the_metrics_records_both_ids_approximated()
    {
        // The control for the test above, and the half of FS-06 §3.1 that keeps it from reading as
        // "step 4 is always faithful": Aptos takes step 4 exactly as Calibri does, resolves to the
        // same Carlito face, and is graded the other way — because its row is `missing-default`,
        // whose substitute states different advances, which is the drift W5001's own message is
        // required to state. Without this arm the suite could not tell §3.1's rule from a blanket
        // re-grade of the section.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(TextFixtures.AptosFamily).Source.ShouldBe(FontSource.MetricSubstitute);

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Approximated),
            (Features.F_TXT_Resolution, FeatureStatus.Approximated),
        ]);
    }

    [Fact]
    public void One_workbook_taking_both_faithful_paths_gets_one_entry_and_one_true_sentence()
    {
        // The (F-TXT-resolution, rendered) aggregate has TWO writers — Honoured, when the requested
        // family was found, and ReportSubstitution, when a metric-compatible row answered it — and
        // ReportBuilder.Add keys on (id, status) and keeps only the FIRST non-null detail. So a
        // workbook that takes both paths gets one entry whose count sums them, under one sentence,
        // and if the two writers disagreed about the wording that sentence would describe whichever
        // resolution happened to come first: FS-09 §6 makes `detail` the rule that fired, and a
        // detail true of half its own occurrences is not one.
        //
        // THREE occurrences and not two, because one of the writers is itself two paths: Honoured
        // serves the exact face and the style-preference order's alike, and the second of those
        // moves advances the first does not. The one sentence has to be true of each — which is
        // what bounds it to the family and sends the face to F-TXT-synthetic-style (FS-06 §3.1).
        //
        // Ordinary rather than exotic — one style record naming a bundled family and another naming
        // Calibri is an everyday workbook — and invisible to the per-family arms next door, which
        // use one ResolverRun each and so never let the two writers meet.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(FontResolver.LastResortFamily).Source.ShouldBe(FontSource.Bundled);
        run.Resolve(TextFixtures.CalibriFamily).Source.ShouldBe(FontSource.MetricSubstitute);

        // A third occurrence, because the honoured path is itself two and the aggregate holds both:
        // FS-06 §1's style-preference order answers a request whose style face the family does not
        // ship, and the resolution stays `rendered` — the family WAS honoured. Selawik ships an
        // upright weight pair and no italic (§2), so this is that path with the bundled set alone,
        // and the assertion on the face is what keeps the arm from going vacuous if §2 ever gains
        // a Selawik italic.
        run.Resolve(TextFixtures.SelawikFamily, italic: true).UsedItalic.ShouldBeFalse(
            "Selawik ships no italic, so §1's preference order is what answered this request");

        FeatureEntry entry = run.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered)
            .ShouldNotBeNull();
        entry.Count.ShouldBe(
            3,
            "two honoured resolutions — one exact, one through the style-preference order — and one "
            + "metric substitution, all in one aggregate");
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldBeNull();

        // Both orders, because "the first non-null wins" means the defect is order-dependent and a
        // one-order test would pass on the wrong wording half the time.
        var reversed = new ResolverRun(TestOptions.Default);
        reversed.Resolve(TextFixtures.CalibriFamily);
        reversed.Resolve(FontResolver.LastResortFamily);

        string detail = entry.Detail.ShouldNotBeNull();
        reversed.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered)
            .ShouldNotBeNull().Detail.ShouldBe(
                detail,
                "the two writers must agree on the wording, or the aggregate's sentence depends on "
                + "which family a workbook happened to name first.");

        // And the sentence has to be true of all three occurrences, not of one. Pinned on the claim
        // it must not make — that a substitution happened — rather than on its exact words: the
        // honoured half of this aggregate substituted nothing, and fonts.substitutions[] is where
        // FS-06 §1 puts which families did.
        detail.ShouldContain("asks for was found, or one whose letters are as wide");
        run.Report.Fonts.Substitutions.ShouldHaveSingleItem()
            .Requested.ShouldBe(TextFixtures.CalibriFamily);

        // The third occurrence is what bounds the sentence: a regular face serving an italic request
        // states different advances, so a detail claiming the page is the REQUEST's would be false
        // of it — and would contradict the entry recorded beside it in this same report, which
        // FS-09 §6 forbids. FS-06 §3.1 puts the geometry claim at the family and leaves the face to
        // F-TXT-synthetic-style; the detail has to name that id rather than swallow its deviation.
        detail.ShouldContain(
            Features.F_TXT_SyntheticStyle,
            customMessage: "the downgraded occurrence's deviation belongs to that id, and the one "
                + "sentence covering all three has to say so rather than claim the page is the "
                + "request's");
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated)
            .ShouldNotBeNull("the entry the detail names, from the third resolution above")
            .Count.ShouldBe(1);

        // §3's own id separates them, which is why one shared sentence costs the reader nothing.
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_metric_compatible_row_served_at_another_style_says_what_the_mapping_did_and_no_more()
    {
        // FS-06 §3.1's boundary, on §3's own id. A `metric-substitute` row is `rendered` because the
        // substitute states the requested family's advances — and then §1's style rule picks the
        // FACE from what that family ships. §2 gives Selawik an upright weight pair and no italic,
        // so an italic Segoe UI request is answered by Selawik Regular: the advances reaching the
        // page are not the request's, and what moved them is §1's downgrade and not §3's mapping.
        // The report says that with F-TXT-synthetic-style `approximated`, so the two `rendered`
        // details have to leave the face to that entry — a sentence claiming the page is the
        // request's would put two contradicting entries in one report, which FS-09 §6 forbids.
        //
        // Reachable with the bundled set alone: no --fonts-dir, no system fonts, one everyday
        // request. FontResolverTests covers the same downgrade on the honoured path; this is the
        // one that reaches it THROUGH the substitution, where both rendered details are in play.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(TextFixtures.SegoeUiFamily, italic: true);

        resolved.Source.ShouldBe(FontSource.MetricSubstitute);
        resolved.UsedFamily.ShouldBe(TextFixtures.SelawikFamily);
        resolved.UsedItalic.ShouldBeFalse("Selawik ships no italic (FS-06 §2), so §1's order answered");

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Rendered),
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated),
        ]);

        foreach (string id in new[] { Features.F_TXT_MetricSubst, Features.F_TXT_Resolution })
        {
            run.Feature(id, FeatureStatus.Rendered).ShouldNotBeNull(id).Detail.ShouldNotBeNull(id)
                .ShouldContain(
                    Features.F_TXT_SyntheticStyle,
                    customMessage: $"{id} rendered must name the id carrying the style deviation "
                        + "rather than claim the page is the request's");
        }

        // Both prose accounts, both at `info`: §3's mapping happened and §1's face was not there.
        // The downgrade names the SUBSTITUTE's family, because that is the family whose faces were
        // searched — FS-06 §3's substitute is matched by §1's own rules.
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldHaveSingleItem()
            .Severity.ShouldBe(WarningSeverity.Info);
        ReportWarning downgrade = run.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem();
        downgrade.Severity.ShouldBe(WarningSeverity.Info);
        downgrade.Message.ShouldBe(
            $"Style italic of '{TextFixtures.SelawikFamily}' not available; used 'regular'.");
    }

    [Fact]
    public void The_two_grades_carry_different_details_and_both_name_section_3_1()
    {
        // FS-09 §6 makes `detail` describe the rule that fired, and after §3.1 there are two rules
        // where there was one — so a `diagnose` reader who finds F-TXT-metric-subst `rendered` is
        // owed the reason it is not a deviation, and cannot be handed the sentence written for the
        // rows that are. Pinned as "different, and each names the section that decided", not as a
        // literal, so the wording stays editable.
        var compatible = new ResolverRun(TestOptions.Default);
        var drifting = new ResolverRun(TestOptions.Default);

        compatible.Resolve(TextFixtures.CalibriFamily);
        drifting.Resolve(TextFixtures.AptosFamily);

        foreach (string id in new[] { Features.F_TXT_MetricSubst, Features.F_TXT_Resolution })
        {
            string rendered = compatible.Feature(id, FeatureStatus.Rendered).ShouldNotBeNull(id).Detail
                .ShouldNotBeNull(id);
            string approximated = drifting.Feature(id, FeatureStatus.Approximated).ShouldNotBeNull(id).Detail
                .ShouldNotBeNull(id);

            rendered.ShouldNotBe(approximated, id);
            rendered.ShouldContain("fonts.substitutions[]", customMessage: id);
            approximated.ShouldContain("fonts.substitutions[]", customMessage: id);
        }
    }

    [Fact]
    public void W5001_says_that_glyphs_differ_and_that_widths_follow_Excel_where_measured()
    {
        // The one message §3 says something extra about: Aptos has no metric-compatible open
        // substitute, so the warning has to say what the reader will actually see. The template is
        // FS-06's own wording, registered by the §1 front; this pins that the rendered sentence
        // still carries it.
        //
        // It stopped saying "column widths may drift" on 2026-11-28, because for THIS family they
        // no longer do: FS-03 OPEN-1's sweep measured Excel's own MDW for Aptos, so an Aptos Normal
        // style gets Excel's column grid out of FS-03 §2.1's table while Carlito draws the glyphs.
        // The clause is hedged ("where they have been measured") rather than flat, because this
        // module raises W5001 for four families and only two of them are in that table — and it
        // cannot tell which case it is in: it sees a family, not a sheet, and FS-03 sits above it.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(TextFixtures.AptosFamily);

        ReportWarning warning = run.Warnings(TextWarnings.NoMetricCompatibleSubstitute).ShouldHaveSingleItem();
        warning.Message.ShouldBe(
            "Font 'Aptos' has no metric-compatible substitute; used 'Carlito'. Glyph shapes differ "
            + "from Excel and line breaks may drift; column widths follow Excel's own metrics for "
            + "'Aptos' where they have been measured.");
    }

    [Fact]
    public void The_approximated_detail_says_what_W5001_says_about_column_widths()
    {
        // One resolution, two sentences, one report: FS-09 §6's `detail` and §7's warning. Both
        // said column widths drift until 2026-11-28. The warning stopped saying it and the detail
        // did not, which put "column widths and line breaks may drift from Excel's output" beside
        // "column widths follow Excel's own metrics for 'Aptos'" in one file, over one occurrence —
        // and a reader owed the rule that fired cannot be handed two answers about the same grid.
        //
        // Pinned as agreement on the clause rather than as a second literal copy of the sentence:
        // either wording stays editable, and what cannot happen is one of them moving alone.
        const string widthClause = "column widths follow Excel's own metrics";

        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(TextFixtures.AptosFamily);

        string message = run.Warnings(TextWarnings.NoMetricCompatibleSubstitute)
            .ShouldHaveSingleItem()
            .Message;
        string detail = run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated)
            .ShouldNotBeNull()
            .Detail
            .ShouldNotBeNull();

        // Ordinal, and spelled out rather than through ShouldContain, whose string overload folds
        // case — the clause is one the FS states, so an equal-but-recased copy is a second wording.
        message.Contains(widthClause, StringComparison.Ordinal).ShouldBeTrue(message);
        detail.Contains(widthClause, StringComparison.Ordinal).ShouldBeTrue(detail);
    }

    [Theory]
    [InlineData("Arial", "Liberation Sans")]
    [InlineData("Helvetica", "Liberation Sans")]
    [InlineData("Times New Roman", "Liberation Serif")]
    [InlineData("Courier New", "Liberation Mono")]
    [InlineData("Segoe UI", "Selawik")]
    [InlineData("Georgia", "Gelasio")]
    public void The_rows_OPEN_1_upgraded_report_a_metric_substitution_and_not_a_fallback(
        string requested,
        string used)
    {
        // What FS-06 OPEN-1's own discovery task said to do "if accepted": move the Arial and Times
        // rows to metric-substitute and retire their W5003. ADR-018 accepted it and brought four
        // more families with it, so this is the whole set of rows whose reported severity moved.
        //
        // The sharp part is the pair of negatives at the end. Before ADR-018 these families came
        // back with reason `fallback`, which is ALSO step 6's reason — so the reason alone could
        // never tell a §3 row from the last resort, and a table that quietly dropped one of these
        // rows would still have produced a `fallback` substitution that looked right. Asserting
        // that W5003 is now absent and W5002 present is what makes the upgrade falsifiable rather
        // than merely plausible.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(requested);

        resolved.Source.ShouldBe(FontSource.MetricSubstitute);
        resolved.UsedFamily.ShouldBe(used);
        resolved.SubstitutionReason.ShouldBe(FontSubstitutionReason.MetricSubstitute.ToToken());
        run.Report.Fonts.Missing.ShouldBeEmpty();

        // And the grade moved with the reason, which is the second thing the upgrade bought. FS-06
        // §3.1 reads the compat status off the `Reason` column, so a row arriving at
        // `metric-substitute` is `rendered`: before ADR-018 these six families were drawn with
        // Carlito's or Caladea's advances and the report said a deviation applied, and they are now
        // drawn with a clone of their own family's and it says none.
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Rendered).ShouldNotBeNull();
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();

        ReportWarning warning = run.Warnings(TextWarnings.MetricCompatibleSubstitution)
            .ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Arial Black", "Liberation Sans")]
    [InlineData("Segoe UI Semibold", "Selawik")]
    public void A_nearest_weight_row_takes_the_bold_face_however_the_request_was_styled(
        string requested,
        string used)
    {
        // FS-06 §3's "(at the nearest weight)" column. The request here is the REGULAR face of a
        // family whose own weight is heavier than either face the substitute ships: Arial Black is
        // 900 and Segoe UI Semibold is 600 against 400 and 700, so 700 is the nearer. A row without
        // the annotation would hand back Regular and the column would mean nothing.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont regular = run.Resolve(requested);

        regular.UsedFamily.ShouldBe(used);
        regular.UsedBold.ShouldBeTrue($"{requested} regular -> {used} bold");
        regular.UsedItalic.ShouldBeFalse(requested);

        // The face is the nearest available; it is not a metric clone, and the report says which.
        // Liberation Sans clones Arial and Selawik clones Segoe UI — neither upstream publishes a
        // clone of the heavier NAMED WEIGHT, whose advances are its own — so these two rows are
        // `missing-default` and raise W5001 at warn, exactly as Aptos does one row up. W5002's
        // "substituted by metric-compatible", at info, would be the false sentence here, and this
        // is the assertion that makes choosing the bold face and claiming compatibility for it two
        // separate decisions rather than one (FS-06 §3).
        regular.SubstitutionReason.ShouldBe(FontSubstitutionReason.MissingDefault.ToToken(), requested);
        run.Report.Fonts.Substitutions.ShouldBe(
            [new FontSubstitution(requested, used, FontSubstitutionReason.MissingDefault)],
            requested);
        ReportWarning drift = run.Warnings(TextWarnings.NoMetricCompatibleSubstitute)
            .ShouldHaveSingleItem(requested);
        drift.Severity.ShouldBe(WarningSeverity.Warn, requested);
        drift.Message.ShouldBe(
            $"Font '{requested}' has no metric-compatible substitute; used '{used}'. Glyph shapes "
            + "differ from Excel and line breaks may drift; column widths follow Excel's own "
            + $"metrics for '{requested}' where they have been measured.",
            requested);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldBeEmpty(requested);

        // And the weight moves the request, it does not replace §1's style rule. Asking for the
        // italic of a nearest-weight family asks step 3 for the substitute's BoldItalic face, and
        // what comes back is that face when the family ships it, and otherwise its Regular one, which
        // is slanted and emboldened, with W5009 to say so. Liberation Sans ships all four and Selawik
        // ships two, so both branches are reached by the two rows here.
        var italicRun = new ResolverRun(TestOptions.Default);

        ResolvedFont italic = italicRun.Resolve(requested, bold: false, italic: true);

        italic.UsedFamily.ShouldBe(used, requested);

        bool shipsBoldItalic = BundledFonts.Faces.Any(face =>
            string.Equals(face.Family, used, StringComparison.Ordinal) && face.Bold && face.Italic);

        if (shipsBoldItalic)
        {
            italic.UsedBold.ShouldBeTrue(requested);
            italic.UsedItalic.ShouldBeTrue(requested);
            italicRun.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty(requested);
            return;
        }

        // FS-06 §3: the bold here is the row's and not the workbook's, so §1's order for a bold italic
        // request does not apply. Excel's Segoe UI Semibold Italic is about as wide as Selawik Regular,
        // and Selawik Bold is 7 to 12 % wider.
        italic.UsedBold.ShouldBeFalse(requested);
        italic.UsedItalic.ShouldBeFalse(requested);
        italic.Synthetic.ShouldBe(SyntheticStyle.Bold | SyntheticStyle.Oblique, requested);
        italicRun.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem(requested);

        // The same where the workbook asks for bold as well: Excel prints both with Segoe UI Semibold Italic.
        ResolvedFont boldItalic = italicRun.Resolve(requested, bold: true, italic: true);
        boldItalic.SourceSha256.ShouldBe(italic.SourceSha256, requested);
        boldItalic.Synthetic.ShouldBe(italic.Synthetic, requested);
    }

    [Theory]
    [InlineData("CALIBRI")]
    [InlineData("calibri")]
    [InlineData("cAlIbRi")]
    [InlineData("APTOS NARROW")]
    [InlineData("times new roman")]
    public void Comparison_is_case_insensitive(string requested)
    {
        // FS-06 §3: "case-insensitive, exact string". Ordinal-case-insensitive specifically — the
        // same fold FS-06 §1's family matcher uses (OPEN-10), and the only one the framework offers
        // whose answer does not depend on the host's ICU build (DEVELOPMENT §6 row 3).
        MetricSubstitutionTable.Instance.Map(requested).ShouldNotBeNull(requested);
    }

    [Theory]
    [InlineData("Calibri Light")]
    [InlineData("Calibri Body")]
    [InlineData("Cali")]
    [InlineData("Times")]
    [InlineData("Times New Roman PS")]
    [InlineData("Aptos Display")]
    [InlineData("Aptos Narrow Bold")]
    [InlineData("Arial Narrow")]
    [InlineData("Helvetica Neue")]
    public void Comparison_is_exact_with_no_prefix_matching(string requested)
    {
        // FS-06 §3: "exact string (no prefix matching)". Calibri Light is a different family with
        // different metrics, and a mapping for it is an FS change rather than a code change — so
        // it falls past step 4 and is reported as the fall-through it is.
        //
        // Which step catches it moved with ADR-018: these all reach step 5b now, not step 6, and
        // the two are distinguishable in exactly the way that matters — 5b names the class's family
        // and honours the requested style, 6 always says Carlito Regular. What did NOT move is the
        // report: reason `fallback`, W5003, and the family in fonts.missing[], because a fall-past
        // is still a fall-past however good the face at the end of it is.
        MetricSubstitutionTable.Instance.Map(requested).ShouldBeNull(requested);

        var run = new ResolverRun(TestOptions.Default);
        ResolvedFont resolved = run.Resolve(requested);

        resolved.Source.ShouldBe(FontSource.FamilyClass, requested);
        resolved.SubstitutionReason.ShouldBe(FontSubstitutionReason.Fallback.ToToken(), requested);
        run.Report.Fonts.Missing.ShouldBe([requested], requested);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull(requested);
        run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
    }

    [Fact]
    public void Cambria_Math_is_not_Cambria_and_step_5b_knows_it_is_a_serif()
    {
        // The one former no-prefix-matching row that FS-06 §1 step 5b's name table DOES carry, kept
        // separate because it now makes a second point. §3 still declines it — Cambria Math is a
        // different family with different metrics and Caladea is not its metric clone — but 5b
        // knows a serif name when the FS has written one down, so it lands on Liberation Serif
        // rather than on the sans face. Both halves matter: step 4 saying no is what keeps the
        // no-prefix-matching rule true, and step 5b saying serif is what the class table is for.
        MetricSubstitutionTable.Instance.Map("Cambria Math").ShouldBeNull();

        var run = new ResolverRun(TestOptions.Default);
        ResolvedFont resolved = run.Resolve("Cambria Math");

        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.UsedFamily.ShouldBe("Liberation Serif");
        run.Report.Fonts.Missing.ShouldBe(["Cambria Math"]);
    }

    [Fact]
    public void Every_row_honours_the_requested_style_within_the_substitute_family()
    {
        // §3 writes "(matching style)" on most rows and names only the family on the Aptos ones.
        // FS-06 §1 owns the choice of face within a matched family, and §3's "Used" column is a
        // family — so §1's style rule applies to every row, which is the only reading consistent
        // with §1. Pinned here for all of them rather than for the ones that happen to spell it.
        //
        // Two rows are excluded and each names itself: a "(at the nearest weight)" row deliberately
        // does NOT honour the requested weight, which is what that annotation says and what
        // A_nearest_weight_row_takes_the_bold_face_however_the_request_was_styled asserts instead.
        foreach (DocumentedRow row in DocumentedRows().Where(static row => !row.SubstituteAtBold))
        {
            foreach (string requested in row.RequestedFamilies)
            {
                foreach ((bool bold, bool italic) in Styles)
                {
                    // The substitute may not ship the requested face — Selawik has no italic
                    // (FS-06 §2) — and §1's answer for that is the style-preference order plus
                    // W5009, not a different family. So the family claim holds for every row and
                    // the style claim is made against what §2 actually bundles.
                    bool shipped = BundledFonts.Faces.Any(face =>
                        string.Equals(face.Family, row.UsedFamily, StringComparison.Ordinal)
                        && face.Bold == bold
                        && face.Italic == italic);

                    var run = new ResolverRun(TestOptions.Default);

                    ResolvedFont resolved = run.Resolve(requested, bold, italic);

                    resolved.UsedFamily.ShouldBe(row.UsedFamily, requested);

                    if (!shipped)
                    {
                        // §1's preference order ran, and it says so: W5009 against the SUBSTITUTE's
                        // name, because that is the family whose face was missing, with the
                        // F-TXT-synthetic-style entry FS-09 §3 owes beside it.
                        ReportWarning downgrade = run.Warnings(TextWarnings.StyleFaceMissing)
                            .ShouldHaveSingleItem($"{requested} {bold}/{italic}");
                        downgrade.Message.ShouldContain(row.UsedFamily);
                        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated)
                            .ShouldNotBeNull($"{requested} {bold}/{italic}");
                        continue;
                    }

                    resolved.UsedBold.ShouldBe(bold, $"{requested} {bold}/{italic}");
                    resolved.UsedItalic.ShouldBe(italic, $"{requested} {bold}/{italic}");

                    // The exact face existed, so the preference order never ran: no W5009, and no
                    // F-TXT-synthetic-style occurrence to go with it.
                    run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
                    run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldBeNull();
                }
            }
        }
    }

    [Fact]
    public void The_one_substitute_family_with_no_italic_is_Selawik_and_the_FS_says_so()
    {
        // The control for the branch above, which a bundle where every family shipped four styles
        // would leave unexecuted — and which a bundle where several families were short would make
        // meaningless. Exactly one §3 substitute is short of a face, it is Selawik's italic, and
        // FS-06 §2's Faces column is where that is stated.
        string[] incomplete =
        [
            .. MetricSubstitutionTable.Rows
                .Select(static row => row.UsedFamily)
                .Distinct(StringComparer.Ordinal)
                .Where(static used => Styles.Any(style => !BundledFonts.Faces.Any(face =>
                    string.Equals(face.Family, used, StringComparison.Ordinal)
                    && face.Bold == style.Bold
                    && face.Italic == style.Italic)))
                .Order(StringComparer.Ordinal),
        ];

        incomplete.ShouldBe(["Selawik"]);
        BundledFonts.Faces
            .Count(static face => string.Equals(face.Family, "Selawik", StringComparison.Ordinal))
            .ShouldBe(2);
    }

    [Fact]
    public void Every_substitute_family_is_one_the_bundled_set_carries()
    {
        // What makes the test above able to pass: §3 may only point at FS-06 §2's families, because
        // step 4 matches its substitute through step 3, and a row naming anything else would fall
        // past step 4 in silence and be caught by step 5b — which would look like a working
        // fallback rather than like a broken table.
        //
        // "Carries", not "carries in all four styles", and the weaker claim is the accurate one:
        // Selawik ships Regular and Bold alone (FS-06 §2, ADR-018). What a row needs is a family
        // step 3 can match, not a family that covers every style — §1's style-preference order
        // covers the rest, and reports W5009 when it runs.
        foreach (string used in MetricSubstitutionTable.Rows
            .Select(static row => row.UsedFamily)
            .Distinct(StringComparer.Ordinal))
        {
            BundledFonts.Faces
                .Any(face => string.Equals(face.Family, used, StringComparison.Ordinal))
                .ShouldBeTrue(used);

            // Every substitute must at least carry the Regular face, because that is the one
            // §1's preference order reaches first and therefore the one that makes the row
            // answerable for any style at all.
            BundledFonts.Faces
                .Any(face => string.Equals(face.Family, used, StringComparison.Ordinal)
                    && !face.Bold
                    && !face.Italic)
                .ShouldBeTrue($"{used} Regular");
        }
    }

    [Fact]
    public void The_resolved_bytes_are_the_vendored_face_the_manifest_records()
    {
        // The other half of "which face": the digest that reaches IR fonts[].sourceSha256 is the
        // bundled file's own, so a substitution cannot quietly hand back something else.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(TextFixtures.CalibriFamily, bold: true);

        BundledFontFace face = BundledFonts.Faces.Single(static candidate =>
            string.Equals(candidate.Family, "Carlito", StringComparison.Ordinal)
            && candidate.Bold
            && !candidate.Italic);
        resolved.SourceSha256.ShouldBe(face.Sha256);
    }

    [Theory]
    [InlineData("Rendlio Absent")]
    [InlineData("Garamond")]
    [InlineData("Tw Cen MT")]
    [InlineData("Carlito")]
    [InlineData("Caladea")]
    [InlineData("Liberation Sans")]
    [InlineData("Selawik")]

    // Empty and blank are families with no row rather than a caller's defect: Map documents
    // ArgumentNullException and nothing else, and a workbook can carry <font name=""/>. A later
    // ThrowIfNullOrWhiteSpace here would turn that workbook into a crash instead of a step-6 hit.
    [InlineData("")]
    [InlineData("   ")]
    public void A_family_with_no_row_declines(string requested) =>
        MetricSubstitutionTable.Instance.Map(requested).ShouldBeNull(requested);

    [Fact]
    public void A_padded_spelling_is_trimmed_the_way_FS_06_section_1_matches()
    {
        MetricSubstitutionTable.Instance.Map("  Calibri ").ShouldNotBeNull();
        MetricSubstitutionTable.Instance.Map("\tAptos Narrow\r\n").ShouldNotBeNull();

        // And the trim does not reach inside the name: §3's spelling has one space.
        MetricSubstitutionTable.Instance.Map("AptosNarrow").ShouldBeNull();
    }

    [Fact]
    public void A_null_family_is_the_callers_defect() =>
        Should.Throw<ArgumentNullException>(() => MetricSubstitutionTable.Instance.Map(null!));

    [Fact]
    public void The_table_is_what_a_conversion_gets_unless_it_says_otherwise()
    {
        // FS-06 §1 lists step 4 as a step of the pipeline, not as an option — so a host that wires
        // nothing still gets §3, and NoMetricSubstitutions is the deliberate opt-out.
        new FontResolverOptions().MetricSubstitutions.ShouldBeSameAs(MetricSubstitutionTable.Instance);
        TestOptions.Default.MetricSubstitutions.ShouldBeSameAs(MetricSubstitutionTable.Instance);
    }

    /// <summary>The four styles a <see cref="FontKey"/> can ask for.</summary>
    private static readonly (bool Bold, bool Italic)[] Styles =
    [
        (false, false),
        (true, false),
        (false, true),
        (true, true),
    ];

    /// <summary>One row of FS-06 §3's table, as the FS prints it.</summary>
    /// <param name="RequestedFamilies">The "Requested family" cell, split on its comma.</param>
    /// <param name="UsedFamily">The "Used" cell, less either of its two annotations.</param>
    /// <param name="SubstituteAtBold">Whether that cell carried <see cref="NearestWeight"/>.</param>
    /// <param name="Reason">The "Reason" cell, as a report enum.</param>
    /// <param name="WarningCode">The code in the "Warning" cell.</param>
    /// <param name="Severity">The severity in that cell's parentheses.</param>
    /// <param name="Status">The "Compat status of affected text" cell, as a report enum.</param>
    private sealed record DocumentedRow(
        ImmutableArray<string> RequestedFamilies,
        string UsedFamily,
        bool SubstituteAtBold,
        FontSubstitutionReason Reason,
        string WarningCode,
        WarningSeverity Severity,
        FeatureStatus Status);

    /// <summary>FS-06 §3's table, row by row.</summary>
    private static List<DocumentedRow> DocumentedRows()
    {
        string markdown = TextRepoPaths.Doc(Fs06);
        int start = markdown.IndexOf(TableHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, TableHeading);

        int end = markdown.IndexOf("\n## ", start + TableHeading.Length, StringComparison.Ordinal);
        string section = end < 0 ? markdown[start..] : markdown[start..end];

        List<DocumentedRow> rows = [];
        foreach (string line in section.Split('\n'))
        {
            string[] cells = line.Split('|');
            if (cells.Length < 7)
            {
                continue;
            }

            Match warning = WarningCell().Match(cells[4].Trim());
            if (!warning.Success)
            {
                // The header row and the `|---|` rule, and any prose line that happens to carry
                // enough pipes — a row is a row only when its Warning cell is one.
                continue;
            }

            string used = cells[2].Trim();
            rows.Add(new DocumentedRow(
                [.. cells[1].Split(',').Select(static family => family.Trim())],
                used.Replace(MatchingStyle, string.Empty, StringComparison.Ordinal)
                    .Replace(NearestWeight, string.Empty, StringComparison.Ordinal),
                used.Contains(NearestWeight, StringComparison.Ordinal),
                Token<FontSubstitutionReason>(cells[3].Trim(), static reason => reason.ToToken()),
                warning.Groups["code"].Value,
                Token<WarningSeverity>(warning.Groups["severity"].Value, static severity => severity.ToToken()),
                Token<FeatureStatus>(cells[5].Trim().Trim('`'), static status => status.ToToken())));
        }

        return rows;
    }

    /// <summary>The one enum value whose schema token the FS cell spells.</summary>
    /// <typeparam name="T">The enum.</typeparam>
    /// <param name="cell">The cell's text.</param>
    /// <param name="token">How that enum spells a value.</param>
    /// <returns>The value.</returns>
    private static T Token<T>(string cell, Func<T, string> token)
        where T : struct, Enum =>
        Enum.GetValues<T>().Single(value => string.Equals(token(value), cell, StringComparison.Ordinal));

    /// <summary>FS-06 §3's Warning cell: a code, then its severity in parentheses.</summary>
    [GeneratedRegex(@"^(?<code>W\d{4}) \((?<severity>[a-z]+)\)$")]
    private static partial Regex WarningCell();
}
