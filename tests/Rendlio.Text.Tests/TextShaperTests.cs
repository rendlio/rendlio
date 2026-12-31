using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6 steps 4 to 7 — font itemization and the M1 fallback chain, shaping with the §6.5
/// feature set, glyph emission, and the missing-glyph report.
/// </summary>
public sealed class TextShaperTests
{
    [Fact]
    public void The_feature_set_is_exactly_the_six_flags_FS_06_65_states()
    {
        // Recorded to verify, not measured — FS-06 OPEN-3. The assertion exists so that a flag
        // flipped without the FS text moving fails here rather than quietly changing every golden.
        ShapingFeatures.Describe().ShouldBe(
        [
            ("kern", 1u),
            ("liga", 1u),
            ("calt", 1u),
            ("dlig", 0u),
            ("hlig", 0u),
            ("smcp", 0u),
        ]);
    }

    [Fact]
    public void The_kerning_pair_and_the_standard_ligature_both_fire()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.ShapeText(TextFixtures.ShapedText);

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Unicode.ShouldBe(TextFixtures.ShapedText);
        op.Glyphs.Select(glyph => glyph.Gid).ShouldBe(
        [
            CarlitoTables.CapitalA,
            CarlitoTables.CapitalV,
            CarlitoTables.Space,
            CarlitoTables.FiLigature,
        ]);

        // The ligature: five characters, four glyphs, and f + i is the one that merged.
        op.Glyphs.Count.ShouldBe(4);
        op.Glyphs.Select(glyph => glyph.Gid).ShouldNotContain(CarlitoTables.SmallF);
        op.Glyphs.Select(glyph => glyph.Gid).ShouldNotContain(CarlitoTables.SmallI);

        // The kerning pair: A's advance is its hmtx advance plus GPOS's pair adjustment, which is
        // what makes it falsifiable — an unkerned run would report the hmtx advance alone.
        op.Glyphs[0].AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA + CarlitoTables.KernAV));
        op.Glyphs[0].AdvPt.ShouldNotBe(CarlitoTables.Pt(CarlitoTables.AdvanceA));

        op.Glyphs[1].AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceV));
        op.Glyphs[2].AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceSpace));
        op.Glyphs[3].AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceFiLigature));
    }

    /// <summary>
    /// A run that states its own kerning, as a shape's does (FS-19 §7.3): the pair is kerned or not, and the
    /// letters stay letters either way.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_run_that_states_its_kerning_is_kerned_as_it_says_and_joined_by_no_ligature(bool kerned)
    {
        using var run = new ShaperRun(TestOptions.Default);

        IrTextOp op = run.Shape(ShapedRuns.Of(TextFixtures.ShapedText) with { Kerned = kerned }).Ops.ShouldHaveSingleItem();
        op.Glyphs.Select(glyph => glyph.Gid).ShouldBe(
        [
            CarlitoTables.CapitalA,
            CarlitoTables.CapitalV,
            CarlitoTables.Space,
            CarlitoTables.SmallF,
            CarlitoTables.SmallI,
        ]);
        op.Glyphs[0].AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA + (kerned ? CarlitoTables.KernAV : 0)));
    }

    [Fact]
    public void An_emitted_op_carries_the_run_style_and_line_relative_coordinates()
    {
        using var run = new ShaperRun(TestOptions.Default);

        IrTextOp op = run.ShapeText(TextFixtures.ShapedText).Ops.ShouldHaveSingleItem();

        op.FontId.ShouldBe(0);
        op.SizePt.ShouldBe(ShapedRuns.SizePt);
        op.Rgba.ShouldBe(ShapedRuns.Rgba);
        op.Dir.ShouldBe(IrTextDirection.Ltr);

        // The segment's own origin: FS-03 adds the cell rect and the baseline it computed.
        op.XPt.ShouldBe(0.0);
        op.YBaselinePt.ShouldBe(0.0);

        // Horizontal LTR shaping puts nothing on the offsets.
        op.Glyphs.ShouldAllBe(glyph => glyph.DxPt == 0.0 && glyph.DyPt == 0.0);
    }

    [Fact]
    public void The_run_advance_is_the_sum_of_its_glyph_advances()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.ShapeText(TextFixtures.ShapedText);

        double expected = CarlitoTables.Pt(CarlitoTables.AdvanceA + CarlitoTables.KernAV)
            + CarlitoTables.Pt(CarlitoTables.AdvanceV)
            + CarlitoTables.Pt(CarlitoTables.AdvanceSpace)
            + CarlitoTables.Pt(CarlitoTables.AdvanceFiLigature);

        line.AdvancePt.ShouldBe(expected);
        line.RunAdvancesPt.ShouldHaveSingleItem().ShouldBe(expected);
    }

    [Fact]
    public void Filtering_happens_before_shaping_and_is_what_reaches_the_IR()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(ShapedRuns.Of("A\u0001B\tC"));

        // The C0 control is gone and the tab is one space, so the op's unicode — which FS-07 builds
        // a ToUnicode CMap from — describes exactly the characters that were shaped.
        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Unicode.ShouldBe("AB C");
        op.Glyphs.Count.ShouldBe(4);
        line.MissingGlyphCount.ShouldBe(0);
    }

    [Fact]
    public void A_script_change_produces_a_second_run_in_the_same_font()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Latin then Cyrillic, both covered by Carlito. §6.2 cuts the subrun and §6.5 shapes each
        // with its own script, so one styled run becomes two ops sharing one font.
        ShapedLine line = run.Shape(ShapedRuns.Of("A\u0434"));

        line.Ops.Count.ShouldBe(2);
        line.Ops[0].Unicode.ShouldBe("A");
        line.Ops[1].Unicode.ShouldBe("\u0434");
        line.Ops[0].FontId.ShouldBe(line.Ops[1].FontId);

        // The pen carries across: the second op starts where the first one ended.
        line.Ops[0].XPt.ShouldBe(0.0);
        line.Ops[1].XPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA));
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Several_styled_runs_advance_one_pen_and_report_one_width_each()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(
            ShapedRuns.Of("A"),
            ShapedRuns.Of("V"),
            ShapedRuns.Of(" "));

        line.Ops.Count.ShouldBe(3);
        line.RunAdvancesPt.Count.ShouldBe(3);

        // Each styled run is shaped alone, so no kerning pair spans the boundary: A keeps its own
        // hmtx advance where a single run "AV" would have kerned it.
        line.RunAdvancesPt[0].ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA));
        line.RunAdvancesPt[1].ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceV));
        line.RunAdvancesPt[2].ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceSpace));

        line.Ops[0].XPt.ShouldBe(0.0);
        line.Ops[1].XPt.ShouldBe(line.RunAdvancesPt[0]);
        line.Ops[2].XPt.ShouldBe(line.RunAdvancesPt[0] + line.RunAdvancesPt[1]);
        line.AdvancePt.ShouldBe(line.RunAdvancesPt.Sum());
    }

    [Fact]
    public void A_run_that_filtering_empties_contributes_no_op_but_keeps_its_slot()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(
            ShapedRuns.Of(string.Empty),
            ShapedRuns.Of("A"),
            ShapedRuns.Of("\u0001\u0002"));

        // RunAdvancesPt is index-aligned with the caller's runs — FS-06 §8 reads it by run — while
        // Ops carries only what was drawn.
        line.Ops.ShouldHaveSingleItem();
        line.RunAdvancesPt.ShouldBe([0.0, CarlitoTables.Pt(CarlitoTables.AdvanceA), 0.0]);
        line.AdvancePt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA));
    }

    [Fact]
    public void A_segment_with_no_runs_at_all_shapes_to_nothing_and_still_records_the_pipeline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape();

        line.Ops.ShouldBeEmpty();
        line.RunAdvancesPt.ShouldBeEmpty();
        line.AdvancePt.ShouldBe(0.0);
        line.MissingGlyphCount.ShouldBe(0);
        run.Report.Warnings.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe([(Features.F_TXT_Shaping, FeatureStatus.Rendered)]);
    }

    [Fact]
    public void The_cluster_map_keeps_a_ligature_whole()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.ShapeText(TextFixtures.ShapedText);

        // FS-06 §11.6's gid -> unicode handoff reads this: the ligature's cluster covers both
        // characters and points at the one glyph that replaced them, which is what makes the map
        // ligature-safe.
        IReadOnlyList<ShapedCluster> clusters = line.Runs.ShouldHaveSingleItem().Clusters;
        clusters.ShouldBe(
        [
            new ShapedCluster(0, 1, 0, 1),
            new ShapedCluster(1, 1, 1, 1),
            new ShapedCluster(2, 1, 2, 1),
            new ShapedCluster(3, 2, 3, 1),
        ]);
    }

    [Fact]
    public void The_cluster_map_keeps_a_base_and_its_mark_together_when_the_font_composes_them()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // "e" + combining acute + "x". Carlito's shaping composes the first two into one glyph, so
        // its cluster covers two characters; "x" is its own.
        ShapedLine line = run.Shape(ShapedRuns.Of("e\u0301x"));

        IReadOnlyList<ShapedCluster> clusters = line.Runs.ShouldHaveSingleItem().Clusters;
        clusters.Count.ShouldBe(2);
        clusters[0].TextStart.ShouldBe(0);
        clusters[0].TextLength.ShouldBe(2);
        clusters[0].GlyphCount.ShouldBe(1);
        clusters[1].TextStart.ShouldBe(2);
        clusters[1].TextLength.ShouldBe(1);
    }

    [Fact]
    public void An_uncovered_range_hops_the_chain_and_reports_the_substitution()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        // The fixture face covers the ten digits and nothing else, so "5" resolves through FS-06 §1
        // step 1 and "A" is a maximal uncovered range that §6.4 re-resolves down the M1 chain.
        ShapedLine line = run.Shape(ShapedRuns.Of("5A", TextFixtures.SansFamily));

        line.Ops.Count.ShouldBe(2);
        line.Ops[0].Unicode.ShouldBe("5");
        line.Ops[1].Unicode.ShouldBe("A");
        line.Ops[1].FontId.ShouldNotBe(line.Ops[0].FontId);
        line.Ops[1].Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(CarlitoTables.CapitalA);
        line.MissingGlyphCount.ShouldBe(0);

        ResolvedFont hop = run.Resolver.GetFace(line.Ops[1].FontId);
        hop.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        hop.Source.ShouldBe(FontSource.ScriptFallback);
        hop.SubstitutionReason.ShouldBe("fallback");

        // FS-06 §1's reporting contract for a step-5 hop: the substitutions row and the warning,
        // through the resolver's own mechanism.
        FontSubstitution substitution = run.Report.Fonts.Substitutions.ShouldHaveSingleItem();
        substitution.Requested.ShouldBe(TextFixtures.SansFamily);
        substitution.Used.ShouldBe(FontResolver.LastResortFamily);
        substitution.Reason.ShouldBe(FontSubstitutionReason.Fallback);

        // W5010 and not W5003: the font is there and drew the rest (RE-522).
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();
        ReportWarning warning = run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe(
            $"Some characters are not in the font used for '{TextFixtures.SansFamily}'; they are drawn with "
            + $"'{FontResolver.LastResortFamily}'.");

        // But NOT fonts.missing[]. §1 appends the family for a font "resolved ONLY by step 5/6",
        // and this one was resolved by step 1 — it is in fonts[], it drew the "5", and telling the
        // user to install it would name a font they already supplied. A hop is per uncovered range,
        // not per request.
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Resolver.GetFace(line.Ops[0].FontId).Source.ShouldBe(FontSource.UserDir);
    }

    [Fact]
    public void A_family_nothing_can_answer_is_reported_missing_and_stays_missing_across_a_hop()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The other side of the rule. Nothing carries this family, so §1 resolves it at step 6 and
        // it IS missing; the uncovered U+0301 then hops step 5 onto Caladea. The family stays on
        // fonts.missing[] across the hop, because steps 1→4 never answered for it.
        ShapedLine line = run.Shape(ShapedRuns.Of("\u0301", ShapedRuns.AbsentFamily));

        run.Report.Fonts.Missing.ShouldBe([ShapedRuns.AbsentFamily]);

        // Two resolutions whose UsedFamily differs from the request, so two rows — step 5b's onto
        // Carlito and step 5's onto Caladea, in the report's own ordinal order — and one W5003,
        // deduped by the resolver's ledger on (family, reason).
        run.Report.Fonts.Substitutions.Select(row => row.Used)
            .ShouldBe([CaladeaTables.Family, FontResolver.LastResortFamily]);
        run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();

        // Step 5b took id 0 for the run itself; step 5 took id 1 for the range it could not draw.
        // The two are different steps with the same reason, which is what makes the fonts.missing[]
        // assertion above worth making: §1's list is for a family reached ONLY by 5/5b/6, and both
        // of these are, so the family is on it once and not twice.
        line.Ops.ShouldHaveSingleItem().FontId.ShouldBe(1);
        run.Resolver.GetFace(0).Source.ShouldBe(FontSource.FamilyClass);
        run.Resolver.GetFace(1).Source.ShouldBe(FontSource.ScriptFallback);
    }

    [Fact]
    public void The_middle_link_of_the_M1_chain_is_Caladea()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §6.4's M1 chain is "bundled Carlito → Caladea → last resort", and this is the only
        // text that can tell the second link from the third: Carlito's cmap maps no U+0301 and
        // Caladea's maps it to a real glyph, so the chain has to walk past Carlito and stop at
        // Caladea rather than falling through to the last resort.
        ShapedLine line = run.Shape(ShapedRuns.Of("\u0301"));

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.FontId.ShouldBe(1);
        op.Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(CaladeaTables.CombiningAcute);
        op.Glyphs[0].AdvPt.ShouldBe(CaladeaTables.Pt(CaladeaTables.AdvanceCombiningAcute));
        line.MissingGlyphCount.ShouldBe(0);

        ResolvedFont hop = run.Resolver.GetFace(1);
        hop.UsedFamily.ShouldBe(CaladeaTables.Family);
        hop.Source.ShouldBe(FontSource.ScriptFallback);
        hop.SubstitutionReason.ShouldBe("fallback");

        // The run's own font is still Carlito: it resolved at step 3 and only this one range moved.
        run.Resolver.GetFace(0).UsedFamily.ShouldBe(ShapedRuns.BundledFamily);
        run.Resolver.GetFace(0).Source.ShouldBe(FontSource.Bundled);

        FontSubstitution substitution = run.Report.Fonts.Substitutions.ShouldHaveSingleItem();
        substitution.Requested.ShouldBe(ShapedRuns.BundledFamily);
        substitution.Used.ShouldBe(CaladeaTables.Family);
        substitution.Reason.ShouldBe(FontSubstitutionReason.Fallback);

        // The report may not say a font it bundles, lists in fonts[] and drew with is missing.
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void A_family_whose_own_face_covers_the_run_is_never_reported_missing()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        // The control for the case above: the same family, over text its face does cover, so §6.4
        // never re-resolves and nothing is substituted.
        ShapedLine line = run.Shape(ShapedRuns.Of("50", TextFixtures.SansFamily));

        line.Ops.ShouldHaveSingleItem().FontId.ShouldBe(0);
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();
    }

    [Fact]
    public void Two_hops_of_one_family_to_one_other_raise_one_W5010_through_the_resolver_ledger()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Shape(ShapedRuns.Of("5A", TextFixtures.SansFamily));
        run.Shape(ShapedRuns.Of("5V", TextFixtures.SansFamily));

        // FS-06 §1's cadence is once per pair of families per conversion, and §6.4 says
        // the hop reports "through the resolver's reporting/dedup, never a second mechanism".
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldHaveSingleItem();
        run.Report.Fonts.Substitutions.ShouldHaveSingleItem();
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void A_chain_that_ends_back_at_the_requested_family_substitutes_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // U+4E2D is in no bundled face, so the chain runs to step 6 — which is Carlito, the family
        // that was asked for. FS-06 §1's contract turns on UsedFamily != Requested.Family, so this
        // is not a substitution; the characters that still have no glyph are §6.7's W5004 instead.
        ShapedLine line = run.Shape(ShapedRuns.Of("A\u4E2DV"));

        line.Ops.ShouldAllBe(op => op.FontId == 0);
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();
    }

    [Fact]
    public void A_character_no_font_covers_is_drawn_as_notdef_and_counted()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(ShapedRuns.Of("A\u4E2DV"));

        // Three ops, because §6.2 cut three script subruns — Latin, Han, Latin — and §6.5 shapes
        // each with its own script. The font never changes: the Han range walks the whole chain and
        // comes back to the family that was asked for, which is why all three share one font id.
        line.Ops.Count.ShouldBe(3);
        line.Ops.Select(op => op.Unicode).ShouldBe(["A", "\u4E2D", "V"]);
        line.Ops.ShouldAllBe(op => op.FontId == 0);

        line.Ops[1].Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(CarlitoTables.Notdef);
        line.Ops[1].Glyphs[0].AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceNotdef));
        line.MissingGlyphCount.ShouldBe(1);
    }

    [Fact]
    public void A_combining_mark_stays_with_its_base_even_when_the_cmap_has_no_entry_for_it()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Carlito's cmap maps no U+0301, and Caladea's does — so a coverage walk that asked the
        // cmap character by character would send the accent alone down the chain and draw one
        // family's letter under another family's accent. §6.4 walks CLUSTERS, and Carlito draws
        // e + U+0301 as one composed glyph, so nothing is uncovered and nothing is substituted.
        ShapedLine line = run.Shape(ShapedRuns.Of("e\u0301x"));

        line.Ops.ShouldHaveSingleItem().FontId.ShouldBe(0);
        line.Ops[0].Glyphs.Count.ShouldBe(2);
        line.Ops[0].Glyphs.Select(glyph => glyph.Gid).ShouldNotContain(CarlitoTables.Notdef);
        line.MissingGlyphCount.ShouldBe(0);
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void One_W5004_per_cell_carries_the_count_across_every_segment_of_it()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedCell cell = run.Shaper.ShapeCell(
            [
                [ShapedRuns.Of("\u4E2D")],
                [ShapedRuns.Of("\u4E2D\u6587")],
            ],
            TestLocations.Cell);

        cell.Lines.Count.ShouldBe(2);
        cell.MissingGlyphCount.ShouldBe(3);

        ReportWarning warning = run.Warnings(TextWarnings.MissingGlyphs).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldBe(TestLocations.Cell);
        warning.Message.ShouldBe(
            "3 character(s) in Fonts!A1 have no glyph in any available font; rendered as placeholder.");

        FeatureEntry entry = run.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_second_cell_gets_its_own_W5004()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape([ShapedRuns.Of("\u4E2D")], TestLocations.Cell);
        run.Shaper.Shape([ShapedRuns.Of("\u4E2D")], TestLocations.OtherCell);

        // "once per cell" is per cell, not per conversion: two cells with missing glyphs are two
        // facts a user can act on separately.
        IReadOnlyList<ReportWarning> warnings = run.Warnings(TextWarnings.MissingGlyphs);
        warnings.Count.ShouldBe(2);
        warnings.Select(warning => warning.Location).ShouldBe([TestLocations.Cell, TestLocations.OtherCell]);
    }

    [Fact]
    public void A_character_above_the_BMP_counts_as_one()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // U+1F600 is two UTF-16 code units and one character. W5004 says "character(s)", so a
        // surrogate pair must not be counted twice.
        ShapedLine line = run.Shape(ShapedRuns.Of("\U0001F600"));

        line.Ops.ShouldHaveSingleItem().Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(CarlitoTables.Notdef);
        line.MissingGlyphCount.ShouldBe(1);
    }

    [Fact]
    public void A_cell_with_nothing_missing_records_the_faithful_entry_and_no_warning()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.ShapeText(TextFixtures.ShapedText);

        run.Report.Warnings.ShouldBeEmpty();
        FeatureEntry entry = run.Feature(Features.F_TXT_Shaping, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
    }

    [Fact]
    public void Shaping_the_same_segment_twice_produces_byte_identical_canonical_IR()
    {
        // The front's standing determinism check (FS-00 §3 R4): two independent runs over one input
        // must serialize to the same bytes, so no dictionary order, no host locale and no clock can
        // reach the output.
        byte[] first = ShapeOnce();
        byte[] second = ShapeOnce();

        first.ShouldBe(second);

        static byte[] ShapeOnce()
        {
            using var run = new ShaperRun(TestOptions.Default);
            ShapedLine line = run.Shape(
                ShapedRuns.Of(TextFixtures.ShapedText),
                ShapedRuns.Of("\u0434\u03A9", bold: true),
                ShapedRuns.Of("\u4E2D"));
            return ShapedIr.Canonical(run.Resolver, line);
        }
    }

    [Fact]
    public void What_it_emits_is_a_valid_IR_document()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(
            ShapedRuns.Of(TextFixtures.ShapedText),
            ShapedRuns.Of("\u0434", bold: true),
            ShapedRuns.Of("\u4E2D"));

        IrValidationResult result = IrValidator.Validate(ShapedIr.Document(run.Resolver, line));

        result.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void A_bold_run_and_a_regular_run_of_one_family_are_two_fonts()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(ShapedRuns.Of("A"), ShapedRuns.Of("A", bold: true));

        line.Ops.Count.ShouldBe(2);
        line.Ops[0].FontId.ShouldBe(0);
        line.Ops[1].FontId.ShouldBe(1);
        run.Resolver.GetFace(1).UsedBold.ShouldBeTrue();
    }

    [Fact]
    public void A_disposed_shaper_refuses_to_shape()
    {
        var run = new ShaperRun(TestOptions.Default);
        run.Dispose();

        Should.Throw<ObjectDisposedException>(() => run.ShapeText("A"));
    }

    [Fact]
    public void Disposing_twice_is_harmless()
    {
        var run = new ShaperRun(TestOptions.Default);
        run.ShapeText("A");

        run.Dispose();
        run.Dispose();
    }

    [Fact]
    public void The_constructor_refuses_a_missing_resolver_or_report()
    {
        Should.Throw<ArgumentNullException>(() => new TextShaper(null!, new ReportBuilder(TextWarnings.Messages)));

        var resolverRun = new ResolverRun(TestOptions.Default);
        Should.Throw<ArgumentNullException>(() => new TextShaper(resolverRun.Resolver, null!));
    }

    [Fact]
    public void The_boundary_refuses_a_run_it_cannot_shape()
    {
        using var run = new ShaperRun(TestOptions.Default);

        Should.Throw<ArgumentNullException>(() => run.Shaper.Shape(null!, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Shaper.Shape([ShapedRuns.Of("A")], null!));
        Should.Throw<ArgumentNullException>(() => run.Shaper.ShapeCell(null!, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Shaper.ShapeCell([null!], TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Shape(null!));
        Should.Throw<ArgumentException>(() => run.Shape(new StyledRun(null!, new FontKey("Carlito", false, false), 11.0, 0)));
        Should.Throw<ArgumentException>(() => run.Shape(new StyledRun("A", null!, 11.0, 0)));
        Should.Throw<ArgumentException>(() => run.Shape(ShapedRuns.Of("A", "   ")));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void The_boundary_refuses_a_size_the_formula_cannot_use(double sizePt)
    {
        using var run = new ShaperRun(TestOptions.Default);

        Should.Throw<ArgumentOutOfRangeException>(() => run.Shape(ShapedRuns.Of("A", sizePt: sizePt)));
    }

    [Fact]
    public void Nothing_is_shaped_when_an_argument_is_refused()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The check runs over every segment before the first one is shaped, so a bad run late in a
        // cell cannot leave half of it in the report.
        Should.Throw<ArgumentException>(() => run.Shaper.ShapeCell(
            [[ShapedRuns.Of("A")], [ShapedRuns.Of("A", "  ")]],
            TestLocations.Cell));

        run.Report.Features.ShouldBeEmpty();
        run.Report.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// <see cref="TextShaper.Measure"/> and <see cref="TextShaper.Shape"/> return the same line for
    /// the same runs — the equality <c>Measure</c>'s remarks state, and the premise every FS-03 §8
    /// width trigger rests on.
    /// </summary>
    /// <remarks>
    /// §8.1's hash rule and FS-02 §17's fill count decide what to draw from a <c>Measure</c> width
    /// and then draw through <c>ShapeCell</c>. If the two entry points disagreed, each of those
    /// triggers would decide on one number and paint another, and nothing else in this project would
    /// say so: every golden is of the drawn text, and the measurement leaves no trace in one. So the
    /// equality is pinned on the bytes and not on a width.
    /// </remarks>
    [Fact]
    public void Measuring_a_segment_and_shaping_it_produce_the_same_line()
    {
        (ShapedLine Line, byte[] Canonical) measured = Once(static (shaper, runs) => shaper.Measure(runs, TestLocations.Cell));
        (ShapedLine Line, byte[] Canonical) shaped = Once(static (shaper, runs) => shaper.Shape(runs, TestLocations.Cell));

        // Every glyph, advance and placement, and the face each op indexes — FS-08 §6's canonical
        // form of both, so a divergence anywhere in the segment fails here.
        measured.Canonical.ShouldBe(shaped.Canonical);

        // The scalars CellContentLayout actually reads, named so a failure says which one moved.
        measured.Line.AdvancePt.ShouldBe(shaped.Line.AdvancePt);
        measured.Line.MissingGlyphCount.ShouldBe(shaped.Line.MissingGlyphCount);
        measured.Line.RunAdvancesPt.ShouldBe(shaped.Line.RunAdvancesPt);

        // Not vacuous: the segment shaped three runs, took a second face for the bold one, and met a
        // character no bundled face covers. Two empty lines would be equal too.
        measured.Line.RunAdvancesPt.Count.ShouldBe(3);
        measured.Line.AdvancePt.ShouldBeGreaterThan(0.0);
        measured.Line.MissingGlyphCount.ShouldBe(1);
        measured.Line.Ops.Select(static op => op.FontId).Distinct().Count().ShouldBeGreaterThan(1);
    }

    /// <summary>
    /// Measuring records none of the per-cell entries; shaping the same runs records all of them.
    /// The contrast is the reason the second entry point exists.
    /// </summary>
    /// <remarks>
    /// FS-09 §6 aggregates occurrences into a <c>count</c>. A stage that measured through
    /// <c>Shape</c> would publish one cell as several, and that count would then be a number of
    /// measurements — which is why FS-03 §8's pass measures through <c>Measure</c>. Asserted as a
    /// control/treatment pair over one segment, because an absence on its own would also be
    /// satisfied by a shaper that reported nothing at all.
    /// </remarks>
    [Fact]
    public void Measuring_records_none_of_the_per_cell_entries_that_shaping_records()
    {
        using var measured = new ShaperRun(TestOptions.Default);
        using var shaped = new ShaperRun(TestOptions.Default);

        // One character that earns three separate per-cell entries: no bundled face covers it
        // (§6.7's W5004 and F-TXT-shaping) and it is Han (§10's W5006 and F-TXT-cjk).
        StyledRun run = ShapedRuns.Of(UncoveredHan);
        measured.Shaper.Measure([run], TestLocations.Cell);
        shaped.Shaper.Shape([run], TestLocations.Cell);

        measured.Warnings(TextWarnings.MissingGlyphs).ShouldBeEmpty();
        measured.Warnings(TextWarnings.CjkTextDetected).ShouldBeEmpty();
        measured.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldBeNull();
        measured.Feature(Features.F_TXT_Shaping, FeatureStatus.Rendered).ShouldBeNull();
        measured.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBeNull();

        // The treatment arm: same run, same location, and every entry the control arm lacks.
        shaped.Warnings(TextWarnings.MissingGlyphs).ShouldHaveSingleItem();
        shaped.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
        shaped.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        shaped.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull();
    }

    /// <summary>
    /// What measuring does <b>not</b> suppress: FS-06 §1's per-family resolution reporting, which
    /// fires from here as from any shaping — the residue tracked as RE-970.
    /// </summary>
    /// <remarks>
    /// <c>Measure</c>'s remarks bound its silence to the per-cell entries, and §1's are per family.
    /// Pinned at the API so that closing RE-970 by widening the suppression to §1 — which would lose
    /// the row for a later cell that <i>does</i> draw the family, the memo being what makes §1's
    /// cadence per family — fails here rather than in a compat report three stages downstream.
    /// RE-970 landing turns this row red, and that is the signal to update it.
    /// </remarks>
    [Fact]
    public void Measuring_still_writes_the_per_family_resolution_report_because_it_is_not_per_cell()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Nothing carries this family, so §1 resolves it at step 5b, and says so whoever asks first. The
        // uncovered U+0301 then hops onto Caladea, and that is said where the character is drawn (§6.4).
        run.Shaper.Measure([ShapedRuns.Of(CombiningAcute, ShapedRuns.AbsentFamily)], TestLocations.Cell);

        run.Report.Fonts.Missing.ShouldBe([ShapedRuns.AbsentFamily]);
        run.Report.Fonts.Substitutions.Select(static row => row.Used).ShouldBe([FontResolver.LastResortFamily]);
        run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();

        // And still none of the per-cell ones, so both halves of the contract are one assertion
        // apart and neither can be satisfied by silencing the shaper altogether.
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Rendered).ShouldBeNull();
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldBeNull();

        run.Shaper.Shape([ShapedRuns.Of(CombiningAcute, ShapedRuns.AbsentFamily)], TestLocations.Cell);
        run.Report.Fonts.Substitutions.Select(static row => row.Used)
            .ShouldBe([CaladeaTables.Family, FontResolver.LastResortFamily]);
    }

    /// <summary>A measurement of no runs is a line of no width, and records nothing at all.</summary>
    /// <remarks>
    /// The <c>Shape</c> counterpart still records <c>F-TXT-shaping</c> <c>rendered</c> for the
    /// pipeline — <see cref="A_segment_with_no_runs_at_all_shapes_to_nothing_and_still_records_the_pipeline"/>.
    /// This one must not, or FS-03 §8's per-cell probes would each publish an occurrence of it.
    /// </remarks>
    [Fact]
    public void A_measurement_of_no_runs_at_all_is_a_line_of_no_width_and_records_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shaper.Measure([], TestLocations.Cell);

        line.Ops.ShouldBeEmpty();
        line.RunAdvancesPt.ShouldBeEmpty();
        line.AdvancePt.ShouldBe(0.0);
        line.MissingGlyphCount.ShouldBe(0);
        run.Report.Warnings.ShouldBeEmpty();
        run.FeatureEntries.ShouldBeEmpty();
    }

    /// <summary>
    /// The measurement boundary refuses what the shaping boundary refuses, and refuses it before
    /// anything reaches the report.
    /// </summary>
    [Fact]
    public void The_measurement_boundary_refuses_what_the_shaping_boundary_refuses()
    {
        using var run = new ShaperRun(TestOptions.Default);

        Should.Throw<ArgumentNullException>(() => run.Shaper.Measure(null!, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Shaper.Measure([ShapedRuns.Of("A")], null!));
        Should.Throw<ArgumentNullException>(() => run.Shaper.Measure([null!], TestLocations.Cell));
        Should.Throw<ArgumentException>(() => run.Shaper.Measure(
            [new StyledRun(null!, new FontKey(ShapedRuns.BundledFamily, false, false), ShapedRuns.SizePt, 0)],
            TestLocations.Cell));
        Should.Throw<ArgumentException>(() => run.Shaper.Measure(
            [new StyledRun("A", null!, ShapedRuns.SizePt, 0)],
            TestLocations.Cell));
        Should.Throw<ArgumentException>(() => run.Shaper.Measure([ShapedRuns.Of("A", "   ")], TestLocations.Cell));
        Should.Throw<ArgumentOutOfRangeException>(() => run.Shaper.Measure(
            [ShapedRuns.Of("A", sizePt: 0.0)],
            TestLocations.Cell));
        Should.Throw<ArgumentOutOfRangeException>(() => run.Shaper.Measure(
            [ShapedRuns.Of("A", vertAlign: (Rendlio.Model.VertAlignKind)99)],
            TestLocations.Cell));

        // Nothing measured, so nothing resolved and nothing reported — the terms
        // Nothing_is_shaped_when_an_argument_is_refused holds ShapeCell to.
        run.Report.Features.ShouldBeEmpty();
        run.Report.Warnings.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
    }

    /// <summary>A disposed shaper refuses to measure, as it refuses to shape.</summary>
    [Fact]
    public void A_disposed_shaper_refuses_to_measure()
    {
        var run = new ShaperRun(TestOptions.Default);
        run.Dispose();

        Should.Throw<ObjectDisposedException>(() => run.Shaper.Measure([ShapedRuns.Of("A")], TestLocations.Cell));
    }

    /// <summary>A Han ideograph no bundled face covers, composed from its code point.</summary>
    private static string UncoveredHan => char.ConvertFromUtf32(0x4E2D);

    /// <summary>U+0301, which Carlito's cmap does not map and Caladea's does.</summary>
    private static string CombiningAcute => char.ConvertFromUtf32(0x0301);

    /// <summary>One segment through one entry point, as its shaped line and as canonical IR bytes.</summary>
    /// <remarks>
    /// A fresh run per call, so the font ids the bytes carry are assigned by the order this segment
    /// asks and not by anything the other call left in a resolver they shared.
    /// </remarks>
    /// <param name="through">The entry point to take.</param>
    /// <returns>The line and its canonical bytes.</returns>
    private static (ShapedLine Line, byte[] Canonical) Once(
        Func<TextShaper, IReadOnlyList<StyledRun>, ShapedLine> through)
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A kerned pair and a ligature in the requested family, a bold run that takes a second
        // face, and a character no bundled face covers.
        ShapedLine line = through(
            run.Shaper,
            [
                ShapedRuns.Of(TextFixtures.ShapedText),
                ShapedRuns.Of(char.ConvertFromUtf32(0x0434) + char.ConvertFromUtf32(0x03A9), bold: true),
                ShapedRuns.Of(UncoveredHan),
            ]);

        return (line, ShapedIr.Canonical(run.Resolver, line));
    }
}
