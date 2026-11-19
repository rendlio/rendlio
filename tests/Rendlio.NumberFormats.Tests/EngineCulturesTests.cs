using System.Text.RegularExpressions;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// <see cref="EngineCultures"/> — the published half of FS-02 §15.4's snapshot, and the set FS-10
/// §2's <c>--culture</c> is validated against.
/// </summary>
/// <remarks>
/// The tags are held against §15.4's own prose rather than against a list typed here, because that
/// paragraph is the contract: a culture added to <c>tools/gen-cultures</c>' output and not to §15.4,
/// or the reverse, is exactly the drift that would make the CLI accept a tag the engine cannot
/// render — or refuse one it can. What a tag <em>outside</em> the set does is FS-02 <b>OPEN-26</b>
/// and is not decided here.
/// </remarks>
public sealed partial class EngineCulturesTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    [Fact]
    public void The_published_tags_are_exactly_FS02_section_15_4s_own_list()
    {
        // §15.4 writes "0409 en-US, 0809 en-GB, …": an LCID, a space, a tag, in the order the
        // snapshot carries them. Read out of the sentence rather than counted, so a row added on
        // one side only is a red test rather than a silent widening of what the CLI accepts.
        string rule = RepoPaths.Lines(Fs02).Single(
            static line => line.StartsWith("4. Snapshot coverage (M1):", StringComparison.Ordinal));

        string[] published =
        [
            .. SnapshotEntry().Matches(rule).Select(static match => match.Groups["tag"].Value),
        ];

        published.ShouldBe(
            EngineCultures.SupportedTags,
            "FS-02 §15.4 is the snapshot's contract and CultureData.g.cs is its implementation; "
            + "EngineCultures publishes the second and must agree with the first.");
    }

    [Fact]
    public void The_default_engine_culture_is_the_first_tag_and_the_one_section_1_names()
    {
        EngineCultures.SupportedTags[0].ShouldBe(
            CultureSpec.EnUs.Bcp47,
            "§15.4 lists en-US first and §1 makes it the engine default, so the two orders are one.");
    }

    [Fact]
    public void A_tag_the_snapshot_carries_is_supported_and_one_it_does_not_is_not()
    {
        foreach (string tag in EngineCultures.SupportedTags)
        {
            EngineCultures.IsSupported(tag).ShouldBeTrue(tag);
        }

        // A real locale rather than a malformed string: what this asserts is that the boundary is
        // the snapshot and not BCP-47 well-formedness, which is the whole of FS-02 OPEN-26.
        EngineCultures.IsSupported("en-NZ").ShouldBeFalse();
    }

    [Fact]
    public void The_lookup_is_ordinal_so_a_tag_differing_only_in_case_misses()
    {
        // CultureData's own remark: "FS-02 pins no case-folding rule for culture tags, so `en-us`
        // misses and is reported rather than silently accepted."
        EngineCultures.IsSupported("en-us").ShouldBeFalse();
        EngineCultures.IsSupported("EN-US").ShouldBeFalse();
        EngineCultures.IsSupported(" en-US").ShouldBeFalse();
    }

    [Fact]
    public void A_null_tag_is_rejected_at_the_boundary_rather_than_read_as_a_miss()
    {
        Should.Throw<ArgumentNullException>(static () => EngineCultures.IsSupported(null!));
    }

    [Fact]
    public void OPEN_26_states_the_question_and_the_fallback_that_ships()
    {
        // The row that licenses the CLI's refusal. FS-00's first hard rule is that an unstated rule
        // becomes an Open row with a documented fallback rather than an inference, and a fallback
        // implemented against a row that does not say so is the same inference with a citation.
        string row = RepoPaths.Lines(Fs02).Single(
            static line => line.StartsWith("| OPEN-26 |", StringComparison.Ordinal));

        row.ShouldContain("engine culture");
        row.ShouldContain("15.4");
        row.ShouldContain("exit 3");
    }

    [Fact]
    public void Every_published_tag_yields_the_row_behind_it()
    {
        // TryGet is the orchestrator's half of this type (RE-989): FS-03 §13's RenderOptions takes a
        // CultureSpec and not a tag, so a host composing one needs the row. Held against
        // SupportedTags rather than a list typed here, for the reason the first test in this file
        // gives — the two halves must answer for the same snapshot.
        foreach (string tag in EngineCultures.SupportedTags)
        {
            EngineCultures.TryGet(tag, out CultureSpec? culture).ShouldBeTrue(tag);
            culture.ShouldNotBeNull();
            culture.Bcp47.ShouldBe(tag, "a tag must not resolve to a row belonging to another one.");
        }
    }

    [Fact]
    public void A_tag_outside_the_snapshot_yields_null_and_not_the_engine_default()
    {
        // The one thing about this wrapper that is not a forward. CultureData.TryGet hands back the
        // engine default on a miss — deliberately, so its own caller can report FS-02 §15 rule 3 with
        // the fallback already in hand — and this method's [NotNullWhen(true)] promises the opposite
        // shape to a consumer outside the module. A wrapper that forwarded the out-parameter as it
        // stands would compile, would still return false, and would hand en-US to any FS-14 caller
        // that read the value without branching on the bool: `--culture xx-XX` silently rendered as
        // en-US instead of refused, which is FS-02 §1's "a page is not a function of the host locale"
        // failing quietly rather than loudly.
        EngineCultures.TryGet("en-NZ", out CultureSpec? culture).ShouldBeFalse();

        culture.ShouldBeNull(
            "a miss must null the row rather than pass CultureData's engine-default fallback "
            + "through, which would make an unsupported tag indistinguishable from en-US.");
    }

    [Fact]
    public void The_row_lookup_is_ordinal_like_the_membership_test()
    {
        // Same boundary as IsSupported's, asserted separately because they are two methods: a
        // case-folding fix applied to one of them and not the other is exactly the drift that would
        // let the CLI refuse a tag the engine would have resolved.
        EngineCultures.TryGet("en-us", out CultureSpec? lower).ShouldBeFalse();
        lower.ShouldBeNull();

        EngineCultures.TryGet("EN-US", out CultureSpec? upper).ShouldBeFalse();
        upper.ShouldBeNull();

        EngineCultures.TryGet(" en-US", out CultureSpec? padded).ShouldBeFalse();
        padded.ShouldBeNull();
    }

    [Fact]
    public void The_row_is_the_shared_instance_rather_than_a_copy()
    {
        // CultureSpec.EnUs' remarks: the arrays it holds must not be written through, which is only
        // a statement worth making because callers get the instance itself. Reference identity and
        // not equality — CultureSpec is a record, so a defensive copy would satisfy ShouldBe and
        // silently double the per-call cost of the one type FS-02 §5 caches on.
        EngineCultures.TryGet(CultureSpec.EnUs.Bcp47, out CultureSpec? culture).ShouldBeTrue();

        culture.ShouldBeSameAs(CultureSpec.EnUs);
    }

    [Fact]
    public void A_null_tag_is_rejected_by_the_row_lookup_too()
    {
        Should.Throw<ArgumentNullException>(
            static () => EngineCultures.TryGet(null!, out _));
    }

    /// <summary>One <c>LCID tag</c> pair of FS-02 §15.4's snapshot-coverage sentence.</summary>
    [GeneratedRegex(
        @"\b[0-9A-F]{4} (?<tag>[a-z]{2}-[A-Z]{2})\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex SnapshotEntry();
}
