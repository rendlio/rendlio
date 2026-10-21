using HarfBuzzSharp;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6 step 2 — script itemization: the maximal-subrun split, and the three-part attach rule
/// for Common and Inherited characters.
/// </summary>
public sealed class ScriptItemizerTests
{
    [Fact]
    public void The_fallback_when_a_run_has_no_strong_character_is_Latin()
    {
        ScriptItemizer.DefaultScript.ShouldBe(Script.Latin);
    }

    [Theory]

    // The Script property, straight from HarfBuzz's own tables. Pinned by ISO 15924 tag rather
    // than by a .NET enum on purpose: this is the value FS-00 §3 R4 requires to be the same on
    // this box and on the Linux runner, and the tag is what both would have to agree on.
    [InlineData("A", "Latn")]
    [InlineData("\u0434", "Cyrl")]
    [InlineData("\u03A9", "Grek")]
    [InlineData("\u05D0", "Hebr")]
    [InlineData("\u0627", "Arab")]
    [InlineData("\u6F22", "Hani")]
    [InlineData("\u3042", "Hira")]
    [InlineData("\u30A2", "Kana")]
    [InlineData("\uAC00", "Hang")]
    public void A_strong_character_carries_its_own_script(string text, string tag)
    {
        ScriptSpan span = ScriptItemizer.Itemize(text).ShouldHaveSingleItem();

        span.Script.ToString().ShouldBe(tag);
        span.Start.ShouldBe(0);
        span.Length.ShouldBe(text.Length);
    }

    [Theory]

    // Common (Zyyy): space, digit, full stop, hyphen, apostrophe, emoji.
    [InlineData(" ")]
    [InlineData("1")]
    [InlineData(".")]
    [InlineData("-")]
    [InlineData("\u2019")]
    [InlineData("\U0001F600")]

    // Inherited (Zinh): a combining acute accent.
    [InlineData("\u0301")]
    public void A_weak_character_is_never_a_script_of_its_own(string weak)
    {
        ScriptItemizer.IsWeak(UnicodeFunctions.Default.GetScript(char.ConvertToUtf32(weak, 0))).ShouldBeTrue();
    }

    [Fact]
    public void A_weak_character_takes_the_preceding_strong_one()
    {
        // "AV fi": the space is Common and sits between Latin on both sides, so the whole run is
        // one Latin subrun and the shaper sees one shaping run.
        ScriptSpan span = ScriptItemizer.Itemize(TextFixtures.ShapedText).ShouldHaveSingleItem();

        span.Script.ToString().ShouldBe("Latn");
        span.Length.ShouldBe(TextFixtures.ShapedText.Length);
    }

    [Fact]
    public void A_weak_character_prefers_the_preceding_strong_one_over_the_following()
    {
        // Hebrew, space, Latin. The space is Common with a strong character on each side; §6.2
        // says the preceding one wins, so the space belongs to the Hebrew subrun.
        IReadOnlyList<ScriptSpan> spans = ScriptItemizer.Itemize("\u05D0 A");

        spans.Count.ShouldBe(2);
        spans[0].Script.ToString().ShouldBe("Hebr");
        spans[0].Start.ShouldBe(0);
        spans[0].Length.ShouldBe(2);
        spans[1].Script.ToString().ShouldBe("Latn");
        spans[1].Start.ShouldBe(2);
        spans[1].Length.ShouldBe(1);
    }

    [Fact]
    public void A_leading_weak_character_takes_the_following_strong_one()
    {
        // No preceding strong character at all, so §6.2's second clause applies and the combining
        // acute joins the Cyrillic that follows it rather than defaulting to Latin.
        ScriptSpan span = ScriptItemizer.Itemize("\u0301\u0434").ShouldHaveSingleItem();

        span.Script.ToString().ShouldBe("Cyrl");
        span.Length.ShouldBe(2);
    }

    [Fact]
    public void A_run_with_no_strong_character_at_all_is_Latin()
    {
        // §6.2's third clause. Spaces and digits are Common, so this run has nothing to attach to
        // in either direction.
        ScriptSpan span = ScriptItemizer.Itemize(" 12 ").ShouldHaveSingleItem();

        span.Script.ShouldBe(ScriptItemizer.DefaultScript);
        span.Length.ShouldBe(4);
    }

    [Fact]
    public void The_attach_rule_does_not_look_outside_the_styled_run()
    {
        // A run of nothing but spaces ends at Latin even though a caller might be about to shape a
        // Cyrillic run after it: §6.2 splits "each styled run", so the search has that scope and
        // the FS states the fallback for exactly this case.
        ScriptItemizer.Itemize("  ").ShouldHaveSingleItem().Script.ShouldBe(Script.Latin);
        ScriptItemizer.Itemize("\u0434").ShouldHaveSingleItem().Script.ToString().ShouldBe("Cyrl");
    }

    [Fact]
    public void A_script_change_cuts_a_subrun()
    {
        IReadOnlyList<ScriptSpan> spans = ScriptItemizer.Itemize("A\u05D0");

        spans.Count.ShouldBe(2);
        spans[0].Script.ToString().ShouldBe("Latn");
        spans[1].Script.ToString().ShouldBe("Hebr");
    }

    [Fact]
    public void Interior_weak_characters_join_the_preceding_subrun_and_do_not_cut_it()
    {
        // Cyrillic, space, digit, space, Greek: four weak characters in the middle, all of which
        // take the Cyrillic before them, so the split is exactly where the strong script changes.
        IReadOnlyList<ScriptSpan> spans = ScriptItemizer.Itemize("\u0410 1 \u03A9");

        spans.Count.ShouldBe(2);
        spans[0].Script.ToString().ShouldBe("Cyrl");
        spans[0].Start.ShouldBe(0);
        spans[0].Length.ShouldBe(4);
        spans[1].Script.ToString().ShouldBe("Grek");
        spans[1].Start.ShouldBe(4);
        spans[1].Length.ShouldBe(1);
    }

    [Fact]
    public void An_unassigned_code_point_is_a_script_of_its_own()
    {
        // Zzzz is not Common and not Inherited, and §6.2 names only those two as attaching. Treating
        // Unknown as weak would be inventing a rule the FS has not written (CONTRIBUTING.md hard rules).
        IReadOnlyList<ScriptSpan> spans = ScriptItemizer.Itemize("A\U0010FFFF");

        spans.Count.ShouldBe(2);
        spans[0].Script.ToString().ShouldBe("Latn");
        spans[1].Script.ToString().ShouldBe("Zzzz");
        spans[1].Length.ShouldBe(2);
    }

    [Fact]
    public void A_surrogate_pair_is_one_character_and_is_never_cut_in_half()
    {
        // U+1F600 is Common and two code units long. Reading the halves separately would give the
        // low surrogate a script of its own; the span must cover both units and attach as one.
        ScriptSpan span = ScriptItemizer.Itemize("A\U0001F600").ShouldHaveSingleItem();

        span.Script.ToString().ShouldBe("Latn");
        span.Start.ShouldBe(0);
        span.Length.ShouldBe(3);
    }

    [Fact]
    public void An_unpaired_surrogate_does_not_end_the_run()
    {
        // A workbook can store one, and the shaper draws U+FFFD for it — so itemization has to have
        // an answer rather than throwing. U+FFFD is Common, so it attaches to the Latin before it.
        ScriptSpan span = ScriptItemizer.Itemize("A\uD800").ShouldHaveSingleItem();

        span.Script.ToString().ShouldBe("Latn");
        span.Length.ShouldBe(2);
    }

    [Fact]
    public void An_empty_run_itemizes_to_nothing()
    {
        ScriptItemizer.Itemize(string.Empty).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("AV fi")]
    [InlineData("\u05D0 A\u0301 1\u03A9\U0001F600")]
    [InlineData("   ")]
    [InlineData("\u4E2D\u6587 ABC")]
    public void The_spans_tile_the_run_and_none_is_weak(string text)
    {
        IReadOnlyList<ScriptSpan> spans = ScriptItemizer.Itemize(text);

        int next = 0;
        foreach (ScriptSpan span in spans)
        {
            span.Start.ShouldBe(next);
            span.Length.ShouldBeGreaterThan(0);
            ScriptItemizer.IsWeak(span.Script).ShouldBeFalse();
            next += span.Length;
        }

        next.ShouldBe(text.Length);
    }

    [Fact]
    public void Two_itemizations_of_one_run_agree()
    {
        // The whole point of taking the Script property from HarfBuzz rather than from an
        // ICU-backed API: the answer is a function of the pinned native binary. The cross-OS half
        // of this claim is the linux-gate leg, which runs the same assertion on Ubuntu.
        const string Text = "AV fi \u0434\u03A9\u05D0";

        ScriptItemizer.Itemize(Text).ShouldBe(ScriptItemizer.Itemize(Text));
    }
}
