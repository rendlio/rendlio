using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §14 at FS-06 §1's decision point: which attribute the back-ends are told to synthesise for
/// a downgrade, and what the <c>F-TXT-synthetic-style</c> occurrence says about it.
/// </summary>
/// <remarks>
/// <para>
/// The matrix is exhaustive over the shape of the rule rather than illustrative: four families, each
/// shipping exactly one face, asked for each of the four styles — sixteen requests, of which four
/// want nothing synthesised because the face is the one asked for, and twelve are FS-06 §1's
/// downgrade. That is what reaches §14.3's cases, which no fixture does: a family whose only face is
/// Bold answering a Regular request is a deviation with **nothing to synthesise**, because no
/// renderer un-emboldens an outline.
/// </para>
/// <para>
/// <b>Why the detail is asserted as well as the flag.</b> The flag is what the back-ends act on; the
/// detail is what a user reads. One value produces both —
/// <c>FontResolver.Synthetic</c>, evaluated once at the downgrade and carried to the occurrence and
/// to <see cref="ResolvedFont.Synthetic"/> alike — but the detail is prose built from it, and prose
/// can name the wrong verb;
/// <see cref="The_reported_detail_and_the_resolved_flag_are_one_rule"/> is what holds the two to
/// each other over every pair.
/// </para>
/// <para>
/// <b>The matrix is step 1's, and the steps below it are asserted separately.</b> Every row above
/// resolves through <c>--fonts-dir</c>, where §1's style matching is what chooses the face. Steps 5
/// and 6 choose theirs by a key they wrote themselves — "bundled Carlito Regular" — so no style
/// matching runs there and §14 is not reached, which is why
/// <see cref="A_request_only_step_6_answers_synthesises_nothing_and_is_reported_as_a_substitution"/>
/// and the two <c>ResolveScriptFallback</c> facts below it exist: the flags are carried from the
/// decision that reports them, and those are the paths where a derived flag would have fired with
/// nothing reported.
/// </para>
/// </remarks>
public sealed class FontResolverSyntheticStyleTests
{
    private const string Family = "Rendlio Synthetic Probe";

    /// <summary>The four one-face families, keyed by the style that single face carries.</summary>
    private static FixtureFace FaceOf(SyntheticStyle carried) => new(
        "RendlioSyntheticProbe-" + carried.ToString().Replace(", ", string.Empty, StringComparison.Ordinal) + ".ttf",
        Family,
        Bold: carried.HasFlag(SyntheticStyle.Bold),
        Italic: carried.HasFlag(SyntheticStyle.Oblique),
        TextFixtures.FsTypeInstallable);

    /// <summary>
    /// Every (face shipped, style requested) pair, with what FS-06 §14 makes of it. The face's style
    /// is spelled with <see cref="SyntheticStyle"/>'s own flags for brevity — <c>Bold</c> reads
    /// "this face is bold", <c>Oblique</c> "this face is italic" — and the expectation is what is
    /// then missing from it.
    /// </summary>
    public static TheoryData<SyntheticStyle, bool, bool, SyntheticStyle> Matrix()
    {
        TheoryData<SyntheticStyle, bool, bool, SyntheticStyle> data = [];

        foreach (SyntheticStyle shipped in new[]
        {
            SyntheticStyle.None,
            SyntheticStyle.Bold,
            SyntheticStyle.Oblique,
            SyntheticStyle.Bold | SyntheticStyle.Oblique,
        })
        {
            foreach ((bool bold, bool italic) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                // Synthesised exactly when it was asked for and the one shipped face lacks it. The
                // converse — a face carrying what was not asked for — is never removed (§14.3), so
                // it contributes nothing to this column.
                SyntheticStyle expected =
                    (bold && !shipped.HasFlag(SyntheticStyle.Bold) ? SyntheticStyle.Bold : SyntheticStyle.None)
                    | (italic && !shipped.HasFlag(SyntheticStyle.Oblique)
                        ? SyntheticStyle.Oblique
                        : SyntheticStyle.None);

                data.Add(shipped, bold, italic, expected);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void The_resolved_flag_is_what_the_request_asked_for_and_the_face_lacks(
        SyntheticStyle shipped,
        bool bold,
        bool italic,
        SyntheticStyle expected)
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(FaceOf(shipped));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(Family, bold, italic);

        // The premise of every row: the family was found, so what follows is about the missing face
        // and not about a substitution. FS-06 §1 keeps the reason null when the family is honoured.
        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(Family);
        resolved.SubstitutionReason.ShouldBeNull();

        resolved.Synthetic.ShouldBe(expected);

        // Metrics stay the chosen face's — FS-06 §14 moves ink, not layout — so the flags say
        // nothing about which face was used. That is the pair the downgrade compared.
        resolved.UsedBold.ShouldBe(shipped.HasFlag(SyntheticStyle.Bold));
        resolved.UsedItalic.ShouldBe(shipped.HasFlag(SyntheticStyle.Oblique));
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void The_reported_detail_and_the_resolved_flag_are_one_rule(
        SyntheticStyle shipped,
        bool bold,
        bool italic,
        SyntheticStyle expected)
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(FaceOf(shipped));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(Family, bold, italic);
        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);

        bool downgraded = resolved.UsedBold != bold || resolved.UsedItalic != italic;
        if (!downgraded)
        {
            // The face asked for was shipped: no downgrade, so no occurrence at all. Four of the
            // sixteen rows land here, and they are what keeps the twelve below from being satisfied
            // by an engine that reports on every resolution.
            entry.ShouldBeNull();
            run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
            resolved.Synthetic.ShouldBe(SyntheticStyle.None);
            return;
        }

        // FS-06 §1: the downgrade is W5009 (info) and the occurrence is `approximated` — whether or
        // not there is anything to synthesise. §14.3's rows reach this with `expected` None.
        run.Warnings(TextWarnings.StyleFaceMissing).Count.ShouldBe(1);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();

        // The prose and the flags, held to each other: what the detail claims was synthesised, read
        // back as flags, is what the record carries.
        FlagsNamedBy(entry.Detail).ShouldBe(expected);
        resolved.Synthetic.ShouldBe(expected);
    }

    [Fact]
    public void A_face_carrying_more_than_was_asked_for_is_a_downgrade_with_nothing_to_synthesise()
    {
        // FS-06 §14.3, stated once in its own right because it is the case a reader is most likely
        // to think the feature covers: the family ships only Bold Italic, the workbook asks for the
        // regular face, and it is drawn bold and slanted. That IS a deviation and it is reported as
        // one — but nothing un-emboldens an outline, so neither back-end is asked to do anything.
        using TempFontDirectory directory =
            TempFontDirectory.Create().With(FaceOf(SyntheticStyle.Bold | SyntheticStyle.Oblique));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(Family);

        resolved.UsedBold.ShouldBeTrue();
        resolved.UsedItalic.ShouldBeTrue();
        resolved.Synthetic.ShouldBe(SyntheticStyle.None);

        run.Warnings(TextWarnings.StyleFaceMissing).Count.ShouldBe(1);

        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("nothing was synthesised");
        entry.Detail.ShouldContain("FS-06 §14.3");
    }

    [Fact]
    public void The_three_synthesising_details_name_the_subsection_that_performs_each()
    {
        // The detail is FS-09 §6's "what actually happened" and a user's only account of why a
        // page does not match Excel exactly. Each names the attribute and cites the subsection that
        // defines the construction, so a reader can reach the `1/32` and the 12° — and, through
        // them, FS-06 OPEN-20's statement that both are provisional.
        Detail(bold: true, italic: false).ShouldContain("bold was synthesised by emboldening its outlines (FS-06 §14.1).");
        Detail(bold: false, italic: true).ShouldContain("italic was synthesised by shearing its outlines (FS-06 §14.2).");

        string both = Detail(bold: true, italic: true);
        both.ShouldContain("bold and italic were synthesised by emboldening and shearing its outlines");
        both.ShouldContain("(FS-06 §14.1, §14.2).");

        // And all three open by saying which face was used instead, because a detail that named only
        // the synthesis would leave the substitution half of FS-06 §1 unreported.
        foreach (string detail in new[] { Detail(true, false), Detail(false, true), both })
        {
            detail.ShouldStartWith("The requested style face was absent from a family that was otherwise matched");
        }
    }

    [Fact]
    public void One_occurrence_covers_every_run_of_one_font_however_many_cells_ask()
    {
        // FS-06 §1 memoises one resolution per FontKey, so two asks of one key produce one
        // resolution object and one occurrence — the count on it is what says how many cells were
        // affected. (What lets the FS-07 handoffs carry the flags per FONT is a different rule, and
        // SyntheticStyleFontIdentityTests is where it is pinned: an id is assigned per way a face is
        // drawn, these flags included.)
        using TempFontDirectory directory = TempFontDirectory.Create().With(FaceOf(SyntheticStyle.None));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont first = run.Resolve(Family, bold: true);
        ResolvedFont second = run.Resolve(Family, bold: true);

        second.ShouldBeSameAs(first);
        first.Synthetic.ShouldBe(SyntheticStyle.Bold);

        // One occurrence, and the memo means the second ask records nothing further.
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldNotBeNull();
        run.Warnings(TextWarnings.StyleFaceMissing).Count.ShouldBe(1);
    }

    /// <summary>The four styles a request can ask for, as (bold, italic).</summary>
    /// <returns>One row per style.</returns>
    public static TheoryData<bool, bool> EveryRequestedStyle() => new()
    {
        { false, false },
        { true, false },
        { false, true },
        { true, true },
    };

    [Theory]
    [MemberData(nameof(EveryRequestedStyle))]
    public void A_request_only_step_6_answers_synthesises_nothing_and_is_reported_as_a_substitution(
        bool bold,
        bool italic)
    {
        // FS-06 §1 step 6 is defined as "bundled Carlito Regular" and asks for exactly that key, so
        // its match is EXACT and §1's style matching never runs: no W5009, and §14 is not reached.
        // The deviation is real and is reported — it is the one §1 names, a family that was not
        // found at all — so `F-TXT-resolution` is `approximated`, W5003 fires, and the family is on
        // fonts.missing[].
        //
        // This is the row that separates "carried from the decision that reported it" from the
        // obvious `Requested.Bold && !UsedBold`: that expression is TRUE here (asserted below), so a
        // derived flag would embolden and shear this page with nothing in features[] or warnings[]
        // to say it had — the silent approximation FS-00 §10 forbids.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(ShapedRuns.AbsentFamily, bold, italic);

        resolved.Source.ShouldBe(FontSource.LastResort);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.SubstitutionReason.ShouldBe("fallback");

        resolved.Synthetic.ShouldBe(SyntheticStyle.None);
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.FeatureEntries.Select(entry => entry.Id).ShouldNotContain(Features.F_TXT_SyntheticStyle);

        // The premise, stated so a row cannot pass by the request having quietly lost its style:
        // the request is the one this row names, and the face it got carries neither attribute. On
        // the three styled rows that is exactly the pair a derived flag would read as "synthesise";
        // the fourth is the control, where it reads nothing and the row holds for a second reason.
        resolved.Requested.Bold.ShouldBe(bold);
        resolved.Requested.Italic.ShouldBe(italic);
        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();

        // And the substitution half, which is what the report says instead.
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull();
        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(1);
        run.Report.Fonts.Missing.ShouldContain(ShapedRuns.AbsentFamily);
    }

    [Fact]
    public void Two_absent_families_asking_for_different_styles_still_share_the_last_resorts_id()
    {
        // The consequence of the row above, and the reason it is not merely a reporting question:
        // FS-06 §1's ids are per way a face is drawn, so if step 6 synthesised, a bold request and a
        // regular one landing on the one last-resort face would be two ids — two fonts[] rows and
        // two embedded copies of Carlito Regular — for a difference in ink no report mentions.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont regular = run.Resolve("Rendlio Absent Alpha");
        ResolvedFont boldRequest = run.Resolve("Rendlio Absent Beta", bold: true);

        boldRequest.Source.ShouldBe(FontSource.LastResort);
        boldRequest.IrFontId.ShouldBe(
            regular.IrFontId,
            "step 6 draws the Regular face for both requests, so there is one way it is drawn and "
            + "one id — FS-06 §14 is not reached here and cannot split it.");

        run.Resolver.Faces.Count.ShouldBe(1);
    }

    [Fact]
    public void A_styled_request_whose_range_no_bundled_face_covers_reaches_step_6_unsynthesised()
    {
        // The same rule at FS-06 §6.4's entry point, which is a different method — the shaper's
        // re-resolution of an uncovered cluster range (`ResolveScriptFallback`) has its own step-6
        // tail, and it too asks for Carlito Regular by name. Sharper than the row above because the
        // family here is HONOURED: `Carlito` bold in, Carlito Regular out, no substitution row at
        // all, and before RE-1150's fix the weight would have been made up on the spot in silence.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolver.ResolveScriptFallback(
            new FontKey(ShapedRuns.BundledFamily, Bold: true, Italic: true),
            [UncoveredByEveryBundledFace],
            TestLocations.Cell);

        resolved.Source.ShouldBe(FontSource.LastResort);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.SubstitutionReason.ShouldBeNull();

        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();
        resolved.Synthetic.ShouldBe(SyntheticStyle.None);

        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.FeatureEntries.Select(entry => entry.Id).ShouldNotContain(Features.F_TXT_SyntheticStyle);
    }

    [Fact]
    public void A_styled_hop_that_finds_a_covering_family_takes_that_familys_real_face()
    {
        // The other half of §6.4's chain, and the control for the row above: when the hop DOES find
        // a family, it asks that family for the requested style, so a bundled family carrying all
        // four faces answers with the real Bold Italic and there is nothing to synthesise. This is
        // what makes "step 6 synthesises nothing" a statement about step 6 rather than about the
        // fallback chain having no style in it at all — the chain has one, and here it is honoured.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolver.ResolveScriptFallback(
            new FontKey(ShapedRuns.BundledFamily, Bold: true, Italic: true),
            [CoveredOnlyByTheSecondBundledFamily],
            TestLocations.Cell);

        resolved.Source.ShouldBe(FontSource.ScriptFallback);
        resolved.UsedFamily.ShouldNotBe(ShapedRuns.BundledFamily);

        resolved.UsedBold.ShouldBeTrue();
        resolved.UsedItalic.ShouldBeTrue();
        resolved.Synthetic.ShouldBe(SyntheticStyle.None);

        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.FeatureEntries.Select(entry => entry.Id).ShouldNotContain(Features.F_TXT_SyntheticStyle);
    }

    /// <summary>
    /// U+A730 LATIN LETTER SMALL CAPITAL F — mapped by no bundled face, so a §6.4 hop over it walks
    /// the whole chain and ends at step 6. The same character <c>ShapingCoverageTests</c> uses.
    /// </summary>
    private const int UncoveredByEveryBundledFace = 0xA730;

    /// <summary>
    /// U+0301 COMBINING ACUTE ACCENT — Caladea's <c>cmap</c> maps it and Carlito's does not, so a
    /// hop out of Carlito over it lands on the other bundled family rather than on step 6.
    /// </summary>
    private const int CoveredOnlyByTheSecondBundledFamily = 0x0301;

    /// <summary>The detail one downgrade of the Regular-only family reports.</summary>
    /// <param name="bold">Whether to ask for bold.</param>
    /// <param name="italic">Whether to ask for italic.</param>
    /// <returns>The detail.</returns>
    private static string Detail(bool bold, bool italic)
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(FaceOf(SyntheticStyle.None));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(Family, bold, italic);

        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();
        return entry.Detail;
    }

    /// <summary>
    /// The flags a detail claims were synthesised, read back out of its prose.
    /// </summary>
    /// <param name="detail">The occurrence's detail.</param>
    /// <returns>The flags it names.</returns>
    /// <remarks>
    /// Deliberately keyed on the two verbs rather than on the subsection numbers: the verbs are what
    /// a user reads, and a detail that cited §14.1 while saying it had sheared something would
    /// be wrong in the direction this check exists to catch.
    /// </remarks>
    private static SyntheticStyle FlagsNamedBy(string detail) =>
        (detail.Contains("embolden", StringComparison.Ordinal) ? SyntheticStyle.Bold : SyntheticStyle.None)
        | (detail.Contains("shear", StringComparison.Ordinal) ? SyntheticStyle.Oblique : SyntheticStyle.None);
}
