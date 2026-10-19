using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §3's metric-substitution table — the six rows, the comparison rule that reaches them, and
/// what each one reports when it fires.
/// </summary>
/// <remarks>
/// <para>
/// The rows are read out of <c>docs/FS/FS-06-fonts-text.md</c> rather than restated here, the way
/// <see cref="TextWarningsTests"/> reads the warning table. §3 is normative and short, and its
/// failure mode is not a wrong line of code — it is a row that quietly stops matching the FS: an
/// alias added because a workbook wanted one, a reason softened, a substitute repointed. A test
/// that restated the six rows would agree with itself about all of that. This one reddens.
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
    /// The annotation §3 writes on the two <c>metric-substitute</c> rows' "Used" cell. It is not
    /// part of the family name: it says the style rule applies, which
    /// <see cref="Every_row_honours_the_requested_style_within_the_substitute_family"/> pins for
    /// every row rather than for the two that spell it.
    /// </summary>
    private const string MatchingStyle = " (matching style)";

    [Fact]
    public void The_table_is_exactly_the_rows_FS_06_publishes()
    {
        // Six, in the FS's order, and identical cell by cell. Order is asserted because the table
        // is a published contract a reviewer diffs against the FS one line at a time. Compared as
        // rendered lines rather than as tuples so that a mismatch prints the two rows that differ —
        // and because ImmutableArray<string> equality is reference equality over the backing array,
        // which would make every comparison of two equal row sets fail.
        MetricSubstitutionTable.Rows
            .Select(static row => Describe(row.RequestedFamilies, row.UsedFamily, row.Reason))
            .ShouldBe(DocumentedRows()
                .Select(static row => Describe(row.RequestedFamilies, row.UsedFamily, row.Reason)));
    }

    /// <summary>One row as one line, in FS-06 §3's own vocabulary.</summary>
    /// <param name="requestedFamilies">The families the row answers.</param>
    /// <param name="usedFamily">The family used instead.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The line.</returns>
    private static string Describe(
        ImmutableArray<string> requestedFamilies,
        string usedFamily,
        FontSubstitutionReason reason) =>
        $"{string.Join(", ", requestedFamilies)} -> {usedFamily} ({reason.ToToken()})";

    [Fact]
    public void The_FS_still_publishes_six_rows()
    {
        // The control for the test above, which would pass just as happily against an FS section
        // this parser had stopped finding rows in.
        DocumentedRows().Count.ShouldBe(6);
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
                // found a substitute — including for the two missing-default rows, whose reason
                // describes the request and not the chain.
                run.Report.Fonts.Missing.ShouldBeEmpty(requested);
            }
        }
    }

    [Fact]
    public void A_step_4_hit_records_the_pipelines_id_and_section_3s_and_nothing_else()
    {
        // The whole features[] block for one substitution, so the id → status mapping is a thing a
        // reviewer can read rather than infer: FS-06 §1's pipeline substituted (F-TXT-resolution,
        // approximated) and FS-06 §3's table is what decided (F-TXT-metric-subst, approximated).
        // Two ids because they are two claims — a report that carried only the first could not say
        // whether the substitute was the published one or the last resort.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(TextFixtures.CalibriFamily);

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Approximated),
            (Features.F_TXT_Resolution, FeatureStatus.Approximated),
        ]);
    }

    [Fact]
    public void W5001_says_that_widths_and_breaks_will_drift()
    {
        // The one message §3 says something extra about: Aptos has no metric-compatible open
        // substitute, so the warning has to say what the reader will actually see. The template is
        // FS-06's own wording, registered by the §1 front; this pins that the rendered sentence
        // still carries it.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(TextFixtures.AptosFamily);

        ReportWarning warning = run.Warnings(TextWarnings.NoMetricCompatibleSubstitute).ShouldHaveSingleItem();
        warning.Message.ShouldBe(
            "Font 'Aptos' has no metric-compatible substitute; used 'Carlito'. Column widths and "
            + "line breaks may drift from Excel.");
    }

    [Theory]
    [InlineData("Arial", "Carlito")]
    [InlineData("Helvetica", "Carlito")]
    [InlineData("Times New Roman", "Caladea")]
    public void The_fallback_rows_ride_step_4_and_not_the_last_resort(string requested, string used)
    {
        // §3's Arial/Helvetica and Times rows carry reason `fallback`, which is also step 6's
        // reason — so the reason alone cannot tell the two apart, and a table that had quietly
        // dropped these rows would still produce a `fallback` substitution. Three things
        // discriminate, and all three are asserted: the step that answered, the family it answered
        // with (step 6 always says Carlito, so Times New Roman is the sharp case), and
        // fonts.missing[], which FS-06 §1 fills for step 5/6 alone.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(requested);

        resolved.Source.ShouldBe(FontSource.MetricSubstitute);
        resolved.UsedFamily.ShouldBe(used);
        resolved.SubstitutionReason.ShouldBe(FontSubstitutionReason.Fallback.ToToken());
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldNotBeNull();

        // OPEN-1: Liberation Sans/Serif are the metric-compatible answer and bundling them is an
        // M4 evaluation, so at M1 these two rows stay warn-level and are not softened to W5002.
        ReportWarning warning = run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldBeEmpty();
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
    [InlineData("Cambria Math")]
    public void Comparison_is_exact_with_no_prefix_matching(string requested)
    {
        // FS-06 §3: "exact string (no prefix matching)". Calibri Light is a different family with
        // different metrics, and a mapping for it is an FS change rather than a code change — so
        // it falls through to step 6 and is reported as the fall-through it is.
        MetricSubstitutionTable.Instance.Map(requested).ShouldBeNull(requested);

        var run = new ResolverRun(TestOptions.Default);
        ResolvedFont resolved = run.Resolve(requested);

        resolved.Source.ShouldBe(FontSource.LastResort, requested);
        run.Report.Fonts.Missing.ShouldBe([requested], requested);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull(requested);
    }

    [Fact]
    public void Every_row_honours_the_requested_style_within_the_substitute_family()
    {
        // §3 writes "(matching style)" on the Calibri and Cambria rows and names only the family on
        // the other four. FS-06 §1 owns the choice of face within a matched family, and §3's "Used"
        // column is a family — so §1's style rule applies to all six rows, which is the only
        // reading consistent with §1. Pinned here for every row rather than for the two that
        // happen to spell it.
        foreach (DocumentedRow row in DocumentedRows())
        {
            foreach (string requested in row.RequestedFamilies)
            {
                foreach ((bool bold, bool italic) in Styles)
                {
                    var run = new ResolverRun(TestOptions.Default);

                    ResolvedFont resolved = run.Resolve(requested, bold, italic);

                    resolved.UsedFamily.ShouldBe(row.UsedFamily, requested);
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
    public void Every_substitute_family_is_one_the_bundled_set_carries_in_all_four_styles()
    {
        // What makes the test above able to pass: §3 may only point at FS-06 §2's families, because
        // step 4 matches its substitute through step 3 and a row naming anything else would fall
        // through to step 6 in silence.
        foreach (string used in MetricSubstitutionTable.Rows.Select(static row => row.UsedFamily).Distinct(StringComparer.Ordinal))
        {
            foreach ((bool bold, bool italic) in Styles)
            {
                BundledFonts.Faces
                    .Any(face => string.Equals(face.Family, used, StringComparison.Ordinal)
                        && face.Bold == bold
                        && face.Italic == italic)
                    .ShouldBeTrue($"{used} {bold}/{italic}");
            }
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
    [InlineData("Segoe UI")]
    [InlineData("Courier New")]
    [InlineData("Carlito")]
    [InlineData("Caladea")]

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
    /// <param name="UsedFamily">The "Used" cell, less its <see cref="MatchingStyle"/> annotation.</param>
    /// <param name="Reason">The "Reason" cell, as a report enum.</param>
    /// <param name="WarningCode">The code in the "Warning" cell.</param>
    /// <param name="Severity">The severity in that cell's parentheses.</param>
    /// <param name="Status">The "Compat status of affected text" cell, as a report enum.</param>
    private sealed record DocumentedRow(
        ImmutableArray<string> RequestedFamilies,
        string UsedFamily,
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

            rows.Add(new DocumentedRow(
                [.. cells[1].Split(',').Select(static family => family.Trim())],
                cells[2].Trim().Replace(MatchingStyle, string.Empty, StringComparison.Ordinal),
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
