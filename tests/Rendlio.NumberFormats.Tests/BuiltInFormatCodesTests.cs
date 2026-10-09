using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §16's table and FS-01 §6.3's ladder over it, pinned against the document that owns them.
/// </summary>
/// <remarks>
/// <para>The transcription is checked <b>from the FS</b>, not from a second hand-copy in this file:
/// <c>Fs02SeamContractTests</c> already proves §16 accounts for every id in 0–58, and what is left
/// unguarded is whether <see cref="BuiltInFormatCodes"/> says the same thing as the section it
/// transcribes. A hand-copy here could only prove the table equals itself — the same argument
/// <c>ParseWarningsTests.FsTable</c> makes for FS-01's warning rows, and the same failure it was
/// written after.</para>
/// <para>The <c>Pinned</c> comparison runs in both directions on purpose. A missing row means an id
/// silently falls through to a fallback code and starts raising W2103; an extra row means a code
/// this repo invented for an id §16 pins nothing for, which for 41–44 is exactly the error FS-02
/// <b>OPEN-12</b> exists to prevent.</para>
/// </remarks>
public sealed partial class BuiltInFormatCodesTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    [Fact]
    public void Every_code_section_16_prints_is_transcribed_verbatim()
    {
        Dictionary<int, string> printed = Section16Codes();

        // Read before anything is compared to it: a row parser that matched nothing would make
        // every assertion below vacuous. §16 states the count in its own prose, so the two agree
        // or the section was reformatted under the test.
        printed.Count.ShouldBe(32);
        Section16().ShouldContain("**32 ids printed below**");

        foreach ((int id, string code) in printed)
        {
            BuiltInFormatCodes.Pinned.TryGetValue(id, out string? transcribed)
                .ShouldBeTrue(Invariant(id));
            transcribed.ShouldBe(code, Invariant(id));
        }
    }

    [Fact]
    public void The_table_pins_nothing_section_16_does_not_print()
    {
        // The other direction, a separate test because it fails for the opposite reason: a row
        // here that §16 does not print is a code this repo made up.
        BuiltInFormatCodes.Pinned.Keys.Order().ShouldBe(Section16Codes().Keys.Order());
    }

    [Fact]
    public void The_literal_space_in_ids_37_and_38_survives_and_39_and_40_do_not_gain_one()
    {
        // FS-01's fixture-table shorthand calls 37–40 "the literal-space forms", which §16's own
        // text does not bear out — only 37 and 38 carry it. Asserted both ways so neither a
        // reformat that trims the space nor a well-meant "consistency" edit that adds two more
        // gets through; §17 reads a literal space as content, so this is a rendering difference.
        BuiltInFormatCodes.Pinned[37].ShouldBe("#,##0 ;(#,##0)");
        BuiltInFormatCodes.Pinned[38].ShouldBe("#,##0 ;[Red](#,##0)");
        BuiltInFormatCodes.Pinned[39].ShouldBe("#,##0.00;(#,##0.00)");
        BuiltInFormatCodes.Pinned[40].ShouldBe("#,##0.00;[Red](#,##0.00)");
    }

    [Theory]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(26)]
    [InlineData(41)]
    [InlineData(42)]
    [InlineData(43)]
    [InlineData(44)]
    public void The_reserved_number_ids_and_the_unpinned_ids_fall_back_to_General(int id)
    {
        // §16: "23–26 → `General`", and the unpinned block "take the same shape the reserved block
        // takes: map to `General`, emit W2103 once per id, report `approximated`".
        BuiltInFormatCodes.Pinned.ShouldNotContainKey(id);
        BuiltInFormatCodes.Resolve(null, id).ShouldBe(
            new EffectiveNumberFormat(id, BuiltInFormatCodes.General, NumberFormatOrigin.Approximated));
    }

    [Fact]
    public void The_reserved_date_ids_fall_back_to_the_East_Asian_date_code()
    {
        // §16: "they are all date ids in the reserved CJK block: 27–36, 50–58 → `m/d/yyyy`".
        foreach (int id in (int[])[.. Enumerable.Range(27, 10), .. Enumerable.Range(50, 9)])
        {
            BuiltInFormatCodes.Resolve(null, id).ShouldBe(
                new EffectiveNumberFormat(
                    id,
                    BuiltInFormatCodes.ReservedDateFallback,
                    NumberFormatOrigin.Approximated),
                Invariant(id));
        }
    }

    [Fact]
    public void Section_16s_two_fallback_codes_are_the_ones_it_names()
    {
        // The fallback strings are §16's, and the date one is also id 14's pinned code — which is
        // why it is worth pinning that they are still the same string.
        string section = Section16();

        section.ShouldContain("23–26 → `" + BuiltInFormatCodes.General + "`");
        section.ShouldContain("50–58 → `" + BuiltInFormatCodes.ReservedDateFallback + "`");
        BuiltInFormatCodes.Pinned[0].ShouldBe(BuiltInFormatCodes.General);
        BuiltInFormatCodes.Pinned[14].ShouldBe(BuiltInFormatCodes.ReservedDateFallback);
    }

    [Fact]
    public void Every_id_in_0_to_58_resolves_and_nothing_outside_it_does()
    {
        // §16 "is the complete index for the id space 0–58", so the ladder's third step must be
        // unreachable inside that range and the only outcome outside it. 164 is the first id a
        // custom numFmt conventionally takes, and 300 is StyleTableReaderTests' W2001 id.
        foreach (int id in Enumerable.Range(0, 59))
        {
            BuiltInFormatCodes.Resolve(null, id).Origin.ShouldNotBe(
                NumberFormatOrigin.Unknown,
                Invariant(id));
        }

        foreach (int id in (int[])[int.MinValue, -1, 59, 164, 300, int.MaxValue])
        {
            BuiltInFormatCodes.Resolve(null, id).ShouldBe(
                new EffectiveNumberFormat(id, BuiltInFormatCodes.General, NumberFormatOrigin.Unknown),
                Invariant(id));
        }
    }

    [Fact]
    public void A_custom_entry_wins_over_the_built_in_table_and_over_nothing_else()
    {
        // FS-01 §6.3 step 1: "custom numFmts/numFmt entries map id → code and override the built-in
        // table on collision (valid per ECMA-376; no warning)". Three ids in one call, because
        // "wins" and "does not leak onto its neighbours" are the same claim from both sides.
        Dictionary<int, string> custom = new() { [5] = "\"OVERRIDE\"0.000", [30] = "yyyy", [164] = "0.0" };

        BuiltInFormatCodes.Resolve(custom, 5).ShouldBe(
            new EffectiveNumberFormat(5, "\"OVERRIDE\"0.000", NumberFormatOrigin.Custom));
        BuiltInFormatCodes.Resolve(custom, 30).ShouldBe(
            new EffectiveNumberFormat(30, "yyyy", NumberFormatOrigin.Custom));
        BuiltInFormatCodes.Resolve(custom, 164).ShouldBe(
            new EffectiveNumberFormat(164, "0.0", NumberFormatOrigin.Custom));

        // The neighbours of all three, unaffected: pinned, reserved-date fallback, and unknown.
        BuiltInFormatCodes.Resolve(custom, 6).Origin.ShouldBe(NumberFormatOrigin.BuiltIn);
        BuiltInFormatCodes.Resolve(custom, 31).Origin.ShouldBe(NumberFormatOrigin.Approximated);
        BuiltInFormatCodes.Resolve(custom, 165).Origin.ShouldBe(NumberFormatOrigin.Unknown);
    }

    [Fact]
    public void The_models_id_set_and_this_table_answer_the_same_range()
    {
        // Two types now know FS-02 §16's id space: Rendlio.Model's BuiltInNumberFormats, which
        // carries the *set* and decides FS-01's W2001, and this table, which carries the codes.
        // Rendlio.Model may not reference this leaf (FS-00 §4), so nothing but this test stops the
        // two drifting — and a drift means an id that is a built-in to one and a W2001 to the
        // other, which is a warning nobody can act on either way.
        for (int id = -5; id <= 70; id++)
        {
            BuiltInNumberFormats.Contains(id).ShouldBe(
                BuiltInFormatCodes.Resolve(null, id).Origin != NumberFormatOrigin.Unknown,
                Invariant(id));
        }

        BuiltInFormatCodes.Pinned[BuiltInNumberFormats.General].ShouldBe(BuiltInFormatCodes.General);
    }

    [Fact]
    public void Every_pinned_code_compiles_without_a_diagnostic()
    {
        // The point of pinning codes at all is that something compiles them, and a transcription
        // typo that happened to be valid markdown would otherwise sit here until FS-03 called
        // Compile. W2101 is the invalid-code path (§5 step 6) and W2109 the length one — neither
        // may fire for a code FS-02 itself publishes.
        foreach ((int id, string code) in BuiltInFormatCodes.Pinned)
        {
            CompiledFormat compiled = NumberFormatCompiler.Compile(
                code,
                CultureSpec.EnUs,
                date1904: false,
                IndexedPalette.Default.LegacyValues);

            compiled.Diagnostics.ShouldBeEmpty(Invariant(id) + ": " + code);
        }
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>§16, sliced out by heading so no other table in FS-02 can contribute rows.</summary>
    private static string Section16()
    {
        string document = RepoPaths.Text(Fs02);
        int start = document.IndexOf("## 16. ", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "'## 16.' is gone from " + Fs02);
        int end = document.IndexOf("## 17. ", start, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>Every id → code pair §16's table prints; each markdown row prints two.</summary>
    private static Dictionary<int, string> Section16Codes()
    {
        var codes = new Dictionary<int, string>();
        foreach (Match match in BuiltInPair().Matches(Section16()))
        {
            codes.Add(
                int.Parse(match.Groups["id"].Value, CultureInfo.InvariantCulture),
                match.Groups["code"].Value);
        }

        return codes;
    }

    /// <summary>
    /// One <c>| id | `code`</c> pair of §16's table. The code group is deliberately greedy about
    /// spaces — ids 37 and 38 carry a literal one — and stops at the closing backtick.
    /// </summary>
    [GeneratedRegex(@"\|\s*(?<id>[0-9]{1,2})\s*\|\s*`(?<code>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex BuiltInPair();
}
