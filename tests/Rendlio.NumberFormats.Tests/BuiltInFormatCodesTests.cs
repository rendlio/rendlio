using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §16's table and FS-01 §6.3's ladder over it, pinned against the document that owns them.
/// </summary>
/// <remarks>
/// <para>The transcription is checked <b>from the FS</b>, not from a second hand-copy in this file:
/// what is asked is whether <see cref="BuiltInFormatCodes"/> says the same thing as the section it
/// transcribes. A hand-copy here could only prove the table equals itself — the same argument
/// <c>ParseWarningsTests.FsTable</c> makes for FS-01's warning rows, and the same failure it was
/// written after.</para>
/// <para>The <c>Pinned</c> comparison runs in both directions on purpose. A missing row means an id
/// silently falls through to §16.2's alias and starts raising W2103; an extra row means a code this
/// repo invented for an id §16 pins nothing for, which is the error FS-02 <b>OPEN-12</b> was opened
/// to prevent and still prevents — 41–44 are pinned now, but from a reading of Excel's own saved
/// file rather than from memory, and the prohibition is on the latter.</para>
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
        printed.Count.ShouldBe(36);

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
    public void All_four_of_ids_37_to_40_end_section_one_with_the_skip_and_none_carries_a_space()
    {
        // §16 used to print a literal space before the `;` for 37 and 38 and nothing for 39 and 40,
        // transcribed from ECMA-376 §18.8.30. RE-34 read all four back out of Excel and every one
        // carries `_)` instead — measured, and not a locale variant: the regional sweep put all
        // four on the lever and none moved. §16.1 records that the table pins the oracle here.
        //
        // Asserted on all four so neither a revert to the standard's rows nor a half-revert that
        // "restores" the space on 37 and 38 alone gets through. §17 reads a literal space as
        // content and skips a `_` segment, so the two spellings print differently.
        BuiltInFormatCodes.Pinned[37].ShouldBe("#,##0_);(#,##0)");
        BuiltInFormatCodes.Pinned[38].ShouldBe("#,##0_);[Red](#,##0)");
        BuiltInFormatCodes.Pinned[39].ShouldBe("#,##0.00_);(#,##0.00)");
        BuiltInFormatCodes.Pinned[40].ShouldBe("#,##0.00_);[Red](#,##0.00)");

        foreach (int id in (int[])[37, 38, 39, 40])
        {
            BuiltInFormatCodes.Pinned[id].ShouldNotContain(" ;", Case.Sensitive, Invariant(id));
        }
    }

    [Fact]
    public void Id_47_prints_its_colon_and_the_four_accounting_ids_are_pinned()
    {
        // The other two corrections §16.1 carries, both against §18.8.30's rows. Id 47's colon is
        // a printed character — Excel shows `42:48.6` where `mmss.0` gives `4248.6` — and 41–44,
        // which shipped unpinned under OPEN-12, now carry the accounting codes Excel's own writer
        // materialises when it saves.
        BuiltInFormatCodes.Pinned[47].ShouldBe("mm:ss.0");

        BuiltInFormatCodes.Pinned[41].ShouldBe("_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)");
        BuiltInFormatCodes.Pinned[42].ShouldBe("_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)");
        BuiltInFormatCodes.Pinned[43].ShouldBe("_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)");
        BuiltInFormatCodes.Pinned[44].ShouldBe("_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)");

        // The pair that carries the currency symbol and the pair that does not — the distinction
        // §16.3 turns on, and the reason these four are not uniform however alike they look.
        foreach (int id in (int[])[42, 44])
        {
            BuiltInFormatCodes.Pinned[id].ShouldContain("$", Case.Sensitive, Invariant(id));
            BuiltInFormatCodes.MachineComposedIds.ShouldContain(id);
        }

        foreach (int id in (int[])[41, 43])
        {
            BuiltInFormatCodes.Pinned[id].ShouldNotContain("$", Case.Sensitive, Invariant(id));
            BuiltInFormatCodes.MachineComposedIds.ShouldNotContain(id);
        }
    }

    [Theory]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(26)]
    public void The_reserved_number_ids_alias_id_0(int id)
    {
        // §16.2's first alias row. These four are the half of the reserved block Excel's writer
        // renumbers onto id 0, and the only one that is NOT machine-composed — id 0 is `General`,
        // which no regional setting moves — so they owe W2103 and no W2112.
        BuiltInFormatCodes.Pinned.ContainsKey(id).ShouldBeFalse();
        BuiltInFormatCodes.ReservedAliases[id].ShouldBe(0);
        BuiltInFormatCodes.Resolve(null, id).ShouldBe(
            new EffectiveNumberFormat(id, BuiltInFormatCodes.General, NumberFormatOrigin.Approximated));
        BuiltInFormatCodes.IsMachineComposed(id).ShouldBeFalse();
    }

    [Fact]
    public void The_reserved_date_ids_alias_id_14_and_32_to_35_alias_the_time_id()
    {
        // The correction RE-34 forced, and the reason §16.2's table names ids rather than strings.
        // §16 used to call the whole 27–36 block dates; Excel's own writer files 32–35 under id 21,
        // the long TIME id, so those four printed a date for a cell Excel resolves to a time.
        //
        // Both groups asserted in one test because the finding is the SPLIT: two lists that happen
        // to be right individually can still be one bucket if a later edit merges them, and a test
        // per group would not see that. Every id also inherits id 14's or id 21's machine-
        // dependence, which is §16.2's "an alias is a code, not a second table".
        foreach (int id in (int[])[27, 28, 29, 30, 31, 36, .. Enumerable.Range(50, 9)])
        {
            BuiltInFormatCodes.ReservedAliases[id].ShouldBe(14, Invariant(id));
            BuiltInFormatCodes.Resolve(null, id).ShouldBe(
                new EffectiveNumberFormat(
                    id,
                    BuiltInFormatCodes.ReservedDateFallback,
                    NumberFormatOrigin.Approximated,
                    MachineComposed: true),
                Invariant(id));
        }

        foreach (int id in Enumerable.Range(32, 4))
        {
            BuiltInFormatCodes.ReservedAliases[id].ShouldBe(21, Invariant(id));
            BuiltInFormatCodes.Resolve(null, id).ShouldBe(
                new EffectiveNumberFormat(
                    id,
                    BuiltInFormatCodes.ReservedTimeFallback,
                    NumberFormatOrigin.Approximated,
                    MachineComposed: true),
                Invariant(id));
        }

        // Non-vacuity, and the whole point: the two groups do not resolve to the same code. An
        // edit that folded 32–35 back into the date block would satisfy every ShouldBe above if
        // the two constants had also been merged.
        BuiltInFormatCodes.ReservedTimeFallback.ShouldNotBe(BuiltInFormatCodes.ReservedDateFallback);
    }

    [Fact]
    public void Section_16s_alias_targets_are_the_pinned_ids_it_names()
    {
        // §16.2's table is read as ids, and each names a code only by naming a pinned id. Asserted
        // against the section so a table that renumbered a group fails here, and against `Pinned`
        // so the two constants stay the codes of the ids they claim to be.
        string section = Section16();

        section.ShouldContain("| 23–26 | id **0** |");
        section.ShouldContain("| 27–31, 36, 50–58 | id **14** |");
        section.ShouldContain("| 32–35 | id **21** |");

        BuiltInFormatCodes.Pinned[0].ShouldBe(BuiltInFormatCodes.General);
        BuiltInFormatCodes.Pinned[14].ShouldBe(BuiltInFormatCodes.ReservedDateFallback);
        BuiltInFormatCodes.Pinned[21].ShouldBe(BuiltInFormatCodes.ReservedTimeFallback);

        // An alias is never itself aliased, and never also pinned: §16 answers each id once.
        foreach ((int id, int alias) in BuiltInFormatCodes.ReservedAliases)
        {
            BuiltInFormatCodes.Pinned.ContainsKey(id).ShouldBeFalse();
            BuiltInFormatCodes.Pinned.ContainsKey(alias).ShouldBeTrue(Invariant(id));
        }
    }

    [Fact]
    public void The_machine_composed_set_is_the_thirteen_ids_the_lever_moved()
    {
        // §16.3's measurement, transcribed once. The probe varied four HKCU regional settings and
        // watched 24 ids; these thirteen followed and eleven did not. Both halves are asserted,
        // because the ones that did NOT move are what make §16.1's 37–40/47 correction a
        // transcription question rather than a locale one — if 37–40 were in this set, §16 would
        // have no business pinning Excel's spelling for them at all.
        BuiltInFormatCodes.MachineComposedIds.Order()
            .ShouldBe([5, 6, 7, 8, 14, 15, 16, 17, 20, 21, 22, 42, 44]);

        foreach (int id in (int[])[18, 19, 37, 38, 39, 40, 41, 43, 45, 46, 47])
        {
            BuiltInFormatCodes.IsMachineComposed(id).ShouldBeFalse(Invariant(id));
        }

        // Every member is a pinned id: the set is the measurement, and a reserved id reaches it
        // only through its alias (§16.2), never by being listed twice.
        foreach (int id in BuiltInFormatCodes.MachineComposedIds)
        {
            BuiltInFormatCodes.Pinned.ContainsKey(id).ShouldBeTrue(Invariant(id));
        }
    }

    [Fact]
    public void The_machine_composed_predicate_answers_for_every_id_the_ladder_resolves()
    {
        // `IsMachineComposed` is §16.3's question in public form — "true when the caller owes
        // W2112 for this id" — and it was the one member of this table nothing held to an answer
        // of TRUE. The set is asserted by membership, the flag by `Resolve`, and the predicate
        // itself only ever by `ShouldBeFalse`, so `=> false` was a green mutation: measured, 1 980
        // of 1 980 in this assembly, and no other assembly names the member. What that took with
        // it is the alias clause, which is the whole reason the method exists rather than a set
        // lookup at each call site.
        //
        // Pinned as the identity with the ladder's own answer, across §16's whole index space, so
        // the two cannot drift: whichever a caller reads, id 33 gets the same verdict as id 21.
        foreach (int id in Enumerable.Range(0, 59))
        {
            BuiltInFormatCodes.IsMachineComposed(id).ShouldBe(
                BuiltInFormatCodes.Resolve(null, id).MachineComposed,
                Invariant(id));
        }

        // Non-vacuity, and the two arms named one each: id 14 is listed in the set, id 33 reaches
        // the same answer only through §16.2's alias onto id 21, and id 2 is pinned and fixed. The
        // loop above holds just as well for a predicate and a ladder that both answered false.
        BuiltInFormatCodes.IsMachineComposed(14).ShouldBeTrue();
        BuiltInFormatCodes.IsMachineComposed(33).ShouldBeTrue();
        BuiltInFormatCodes.IsMachineComposed(2).ShouldBeFalse();

        // "Ids outside §16's index space are never machine-composed" — the member's own documented
        // contract, and the one claim the loop cannot make.
        foreach (int id in (int[])[int.MinValue, -1, 59, 164, 300, int.MaxValue])
        {
            BuiltInFormatCodes.IsMachineComposed(id).ShouldBeFalse(Invariant(id));
        }
    }

    [Fact]
    public void A_workbooks_own_numFmt_makes_an_id_neither_approximated_nor_machine_composed()
    {
        // §16.3: "A workbook's own `numFmt` suppresses it, as it suppresses everything else in
        // this section: the file said what it wanted, so nothing was composed from a machine."
        // Probed on one id from each group that would otherwise report — a pinned machine-composed
        // id, and a reserved id that inherits machine-dependence through its alias.
        Dictionary<int, string> custom = new() { [14] = "yyyy", [33] = "yyyy" };

        BuiltInFormatCodes.Resolve(custom, 14).ShouldBe(
            new EffectiveNumberFormat(14, "yyyy", NumberFormatOrigin.Custom));
        BuiltInFormatCodes.Resolve(custom, 33).ShouldBe(
            new EffectiveNumberFormat(33, "yyyy", NumberFormatOrigin.Custom));

        // The control: the same two ids without the override do report, so the assertions above
        // are about the override rather than about ids that never reported anything.
        BuiltInFormatCodes.Resolve(null, 14).MachineComposed.ShouldBeTrue();
        BuiltInFormatCodes.Resolve(null, 33).MachineComposed.ShouldBeTrue();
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

        // An empty code is General, under any id (§3).
        BuiltInFormatCodes.Resolve(new Dictionary<int, string> { [14] = string.Empty }, 14).ShouldBe(
            new EffectiveNumberFormat(14, "General", NumberFormatOrigin.Custom));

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
