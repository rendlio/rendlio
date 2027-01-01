namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="TextShaper.Checkpoint"/>: a host is asked again and again while text is shaped, so that no text can keep a
/// run that is over its limit (FS-12 §6 item 2).
/// </summary>
public sealed class ShaperCheckpointTests
{
    private const int Every = TextShaper.CheckpointInterval;

    /// <summary>Every way into the shaper counts: text that is drawn, text that is only measured, and a stack.</summary>
    [Fact]
    public void Each_way_of_shaping_asks_once_its_letters_are_enough()
    {
        int asked = 0;
        using var run = new ShaperRun(TestOptions.Default, () => asked++);
        StyledRun text = ShapedRuns.Of(new string('a', Every));

        Asks(() => run.Shaper.Shape([text], TestLocations.Cell)).ShouldBe(1);
        Asks(() => run.Shaper.Measure([text], TestLocations.Cell)).ShouldBe(1);
        Asks(() => run.Shaper.ShapeCell([[text], [text], [text]], TestLocations.Cell)).ShouldBe(3);

        // Each sign of a stack is shaped by itself, and the least a stretch costs is a hundred letters.
        Asks(() => run.ShapeVertical(new string('a', 1_000))).ShouldBeInRange(1_000 * 100 / Every, 1_000 * 300 / Every);

        int Asks(Action shape)
        {
            asked = 0;
            shape();
            return asked;
        }
    }

    [Fact]
    public void Short_texts_add_up()
    {
        int asked = 0;
        using var run = new ShaperRun(TestOptions.Default, () => asked++);

        for (int at = 0; at < 10; at++)
        {
            run.ShapeText("ab");
        }

        asked.ShouldBe(0, "ten short texts are no work");

        for (int at = 0; at < 1_000; at++)
        {
            run.ShapeText("ab");
        }

        asked.ShouldBeInRange(1_000 * 100 / Every, 1_000 * 300 / Every);
    }

    [Fact]
    public void Lines_without_a_letter_add_up_too()
    {
        int asked = 0;
        using var run = new ShaperRun(TestOptions.Default, () => asked++);

        run.Shaper.ShapeCell([.. Enumerable.Repeat<IReadOnlyList<StyledRun>>([], 1_000)], TestLocations.Cell);

        asked.ShouldBe(1_000 * 100 / Every);
    }

    /// <summary>What a caller measures by itself counts with the rest, and with the least that a stretch costs.</summary>
    [Fact]
    public void Letters_counted_from_outside_add_up_with_those_that_are_shaped()
    {
        int asked = 0;
        using var run = new ShaperRun(TestOptions.Default, () => asked++);

        run.Shaper.Count(Every - 101);
        asked.ShouldBe(0);
        run.ShapeText("a");
        asked.ShouldBe(1);

        run.Shaper.Count(Every - 100);
        asked.ShouldBe(2);
    }

    /// <summary>What it throws ends the call in the middle of the text, and the shaper can still be used and disposed.</summary>
    [Fact]
    public void An_exception_ends_the_call_at_once()
    {
        int asked = 0;
        using var run = new ShaperRun(TestOptions.Default, () =>
        {
            if (++asked == 2)
            {
                throw new OperationCanceledException();
            }
        });

        StyledRun text = ShapedRuns.Of(new string('a', Every));

        Should.Throw<OperationCanceledException>(
            () => run.Shaper.ShapeCell([.. Enumerable.Repeat<IReadOnlyList<StyledRun>>([text], 50)], TestLocations.Cell));

        asked.ShouldBe(2);
        run.ShapeText("ab").Ops.ShouldHaveSingleItem().Unicode.ShouldBe("ab");
    }

    /// <summary>How often it is asked never shows in what is shaped.</summary>
    [Fact]
    public void The_text_is_the_same_with_and_without_it()
    {
        string text = string.Concat(Enumerable.Repeat("AV fi 漢字 ", 2_000));
        using var without = new ShaperRun(TestOptions.Default);
        using var with = new ShaperRun(TestOptions.Default, static () => { });

        with.ShapeText(text).Ops.SelectMany(static op => op.Glyphs)
            .ShouldBe(without.ShapeText(text).Ops.SelectMany(static op => op.Glyphs));
    }
}
