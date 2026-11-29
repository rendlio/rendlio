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
/// detail is what a customer reads. They are computed from the same two comparisons in two places —
/// <c>FontResolver.Synthetic</c> a few statements before the record exists, and
/// <see cref="ResolvedFont.Synthetic"/> on it — and
/// <see cref="The_reported_detail_and_the_resolved_flag_are_one_rule"/> is what holds those two
/// spellings to each other over every pair.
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
        // nothing about which face was used. That is the pair the flags are derived from.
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

        // The two spellings of one rule, held to each other: what the detail claims was synthesised,
        // read back as flags, is what the record carries.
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
