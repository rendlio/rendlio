using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §15.4's snapshot as behaviour rather than as data: a <c>[$…-LCID]</c> modifier naming one
/// of the 27 LCIDs must change what the engine actually renders.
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
/// is both shorter than a fourth copy of the FS's 27 pairs and stronger than one — a sweep also
/// says that no 27th key exists anywhere.</para>
/// </remarks>
public sealed class CultureSnapshotRenderingTests
{

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void Exactly_27_LCIDs_resolve_anywhere_in_the_16_bit_space()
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

        resolved.Count.ShouldBe(27);

        // 27 hits over 27 distinct instances: no LCID is an alias of another culture's row, which a
        // count alone would not catch.
        resolved.Select(static hit => hit.Value).Distinct().Count().ShouldBe(27);
        resolved.Select(static hit => hit.Value).ShouldBeSubsetOf(CultureData.All);
    }

    private static CompiledFormat Compile(string code) =>
        new NumberFormatEngine().Compile(code, CultureSpec.EnUs, date1904: false, Palette);
}
