using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §15.4's snapshot as behaviour rather than as data: a <c>[$…-LCID]</c> modifier naming one
/// of the 26 LCIDs must change what the engine actually renders.
/// </summary>
/// <remarks>
/// <para><b>The claim between the two suites that exist.</b> <c>CultureDataTests</c> proves the
/// committed table holds the right values, and <c>NumberFormatCompilerTests</c> proves a modifier
/// selects the right row into <c>FormatSection.Culture</c>. Neither reaches the output. Before this
/// snapshot landed, nothing could: <c>0409</c> was the only resolvable LCID, so every §15 rule 4
/// path rendered en-US whether the lookup worked or not — a table wired to nothing would have
/// looked identical from outside. These tests close that, so the wiring cannot come loose later
/// with only green data assertions left standing.</para>
/// <para><b>Why the decimal separator is the whole probe.</b> A literal-only section's <c>.</c>
/// (§7 step 11) is the one path through which snapshot data becomes output for <em>every</em> one of
/// the 26 rows, whatever tokens a section carries. It is enough: a section holds one
/// <see cref="CultureSpec"/> instance carrying all ten fields, so a modifier that delivered the
/// right separator delivered the right row. §7's grouping fields
/// (<see cref="CultureSpec.GroupSep"/>, <see cref="CultureSpec.GroupSizes"/>) are now consulted too
/// and <c>NumberSectionRenderingTests</c> drives them through <c>#,##0</c> under en-US, de-DE and
/// hi-IN; §10's month, day and designator names land with a later child.</para>
/// <para><b>Nothing here transcribes §15.4.</b> The list is read back out of the engine through
/// <see cref="CultureData.TryGet(int, out CultureSpec)"/> by sweeping the 16-bit LCID space, which
/// is both shorter than a fourth copy of the FS's 26 pairs and stronger than one — a sweep also
/// says that no 27th key exists anywhere.</para>
/// </remarks>
public sealed class CultureSnapshotRenderingTests
{
    /// <summary>A literal-only section (§7 step 11) whose only culture-dependent output is its
    /// decimal point, so the rendered text is <c>a</c> + the section culture's separator + <c>b</c>.</summary>
    private const string Probe = "\"a\".\"b\"";

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void A_snapshotted_locale_modifier_moves_the_rendered_separator_and_a_miss_does_not()
    {
        // One engine for both codes on purpose: §5 keys the memo on (code, ENGINE culture, date1904)
        // while the SECTION culture is decided by the code string. Two locale modifiers compiled
        // against the same engine culture must therefore not alias each other's program.
        var engine = new NumberFormatEngine();

        // 0407 de-DE is in §15.4 and its decimal separator is a comma (CultureDataTests pins the
        // value). The engine culture stays en-US, so a comma in the output can only have come from
        // the modifier's row.
        CompiledFormat german = engine.Compile($"[$-407]{Probe}", CultureSpec.EnUs, date1904: false, Palette);

        german.Diagnostics.ShouldBeEmpty();
        engine.Format(CellValue.ForNumber(1234.5), german).Segments.ShouldBe([new OutText("a,b")]);

        // 0405 cs-CZ is not in §15.4, so §15 rule 3 applies: the engine culture's dot, and W2104
        // saying so. Without this half the assertion above would also pass on a table that resolved
        // every LCID to de-DE.
        CompiledFormat czech = engine.Compile($"[$-405]{Probe}", CultureSpec.EnUs, date1904: false, Palette);

        Only(czech).Code.ShouldBe(NumberFormatWarnings.UnknownLocaleId);
        czech.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
        engine.Format(CellValue.ForNumber(1234.5), czech).Segments.ShouldBe([new OutText("a.b")]);
    }

    [Fact]
    public void Every_snapshotted_LCID_renders_its_own_separator_through_the_whole_pipeline()
    {
        var engine = new NumberFormatEngine();

        foreach ((int localeId, CultureSpec expected) in Resolvable())
        {
            // The LCID goes back through the parser as a format code writes it — hex, no padding —
            // so this exercises §15's parse and the snapshot lookup, not just the lookup.
            string code = FormattableString.Invariant($"[$-{localeId:X}]{Probe}");
            CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);

            compiled.Diagnostics.ShouldBeEmpty(code);
            compiled.Sections[0].Culture.ShouldBeSameAs(expected, code);
            engine.Format(CellValue.ForNumber(1234.5), compiled)
                .Segments
                .ShouldBe([new OutText("a" + expected.DecimalSep + "b")], code);
        }
    }

    [Fact]
    public void Exactly_26_LCIDs_resolve_anywhere_in_the_16_bit_space()
    {
        // Swept rather than transcribed. §15.4's list is already read out of the FS twice (by
        // CultureDataTests and by the generator's CultureTargetsTests); a third copy would be one
        // more thing to keep in step, and the sweep says something a copy cannot — that no extra
        // key exists at any address, F800 and F400 included, which is what keeps §15 rule 2's two
        // system formats a rule of their own rather than a snapshot row that could shadow it.
        List<KeyValuePair<int, CultureSpec>> resolved = [];
        for (int localeId = 0; localeId <= 0xFFFF; localeId++)
        {
            if (CultureData.TryGet(localeId, out CultureSpec culture))
            {
                resolved.Add(new KeyValuePair<int, CultureSpec>(localeId, culture));
            }
        }

        resolved.Count.ShouldBe(26);

        // 26 hits over 26 distinct instances: no LCID is an alias of another culture's row, which a
        // count alone would not catch.
        resolved.Select(static hit => hit.Value).Distinct().Count().ShouldBe(26);
        resolved.Select(static hit => hit.Value).ShouldBeSubsetOf(CultureData.All);
    }

    [Fact]
    public void The_largest_lookupable_LCID_strips_to_a_rule_3_miss_and_the_next_one_is_malformed()
    {
        // §15's own guard on the value it hands the snapshot, at its edge: W2103's argument is
        // published as an int (§1 consequence 3), so 7FFFFFFF is the largest LCID that reaches the
        // rules at all and 80000000 is the first that is a malformed modifier instead. The pair is
        // what pins that neither end silently wraps.
        CompiledFormat largest = Compile($"[$-7FFFFFFF]{Probe}");

        // Rule 1 sees it as written and reports it as written; rule 3 then sees the low 16 bits,
        // which is FFFF and is in no snapshot row. Both halves are asserted because the value each
        // one names is the evidence that the strip happened between them.
        largest.Diagnostics.Select(static entry => entry.Code)
            .ShouldBe([NumberFormatWarnings.BuiltInApproximated, NumberFormatWarnings.UnknownLocaleId]);
        largest.Diagnostics[0].MessageArgs.ShouldBe([int.MaxValue, "[$-FFFF]"]);
        largest.Diagnostics[1].MessageArgs.ShouldBe([0xFFFF, CultureSpec.EnUs.Bcp47]);
        largest.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);

        CompiledFormat overflowed = Compile($"[$-80000000]{Probe}");

        Only(overflowed).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
    }

    /// <summary>Every LCID the snapshot resolves, paired with the row it resolves to.</summary>
    /// <returns>The 26 pairs, in LCID order.</returns>
    private static IEnumerable<KeyValuePair<int, CultureSpec>> Resolvable()
    {
        for (int localeId = 0; localeId <= 0xFFFF; localeId++)
        {
            if (CultureData.TryGet(localeId, out CultureSpec culture))
            {
                yield return new KeyValuePair<int, CultureSpec>(localeId, culture);
            }
        }
    }

    private static CompiledFormat Compile(string code) =>
        new NumberFormatEngine().Compile(code, CultureSpec.EnUs, date1904: false, Palette);

    private static FormatDiagnostic Only(CompiledFormat compiled)
    {
        compiled.Diagnostics.Count.ShouldBe(1);
        return compiled.Diagnostics[0];
    }
}
