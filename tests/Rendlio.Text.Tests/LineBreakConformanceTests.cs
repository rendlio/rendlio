using System.Globalization;
using System.Text;

namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="LineBreaker"/> against Unicode's own conformance data — every one of
/// <c>LineBreakTest.txt</c>'s cases, not a chosen subset of them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the whole file is committed.</b> A conformance oracle that someone picked rows out of
/// cannot tell a reader whether the rows were picked before or after the implementation failed
/// them. The file is Unicode's, it is the only executable oracle UAX&#160;#14 has, and it is what
/// makes FS-06 §12's "conformant" a measurement rather than a claim — so it is here whole, at
/// <c>spec/fixtures/TXT/linebreak-uax14/LineBreakTest.txt</c>, vendored under the Unicode licence
/// (ADR-017) and declared in <c>spec/dependency-policy.json</c> like any other third-party file.
/// </para>
/// <para>
/// <b>What a failure here means.</b> The file's own comment column names the rule that decided each
/// position, so a mismatch arrives with the rule number attached — <c>[21.01]</c> is LB21's first
/// form, <c>[999.0]</c> is LB31. The failure message carries the whole line for that reason.
/// </para>
/// <para>
/// <b>The file's tailoring is the one the implementation takes.</b> Its header says the cases use
/// the number tailoring of UAX&#160;#14 §8.2 Example 7, and <see cref="LineBreaker"/> implements
/// that tailoring deliberately — the reasons are in its remarks and in FS-06 §12. If that choice
/// were ever reversed, this suite is where it would show, as several hundred number rows going red
/// at once rather than as a quiet drift in row heights.
/// </para>
/// </remarks>
public sealed class LineBreakConformanceTests
{
    private const string Fixture = "TXT/linebreak-uax14";

    private const char Break = '÷';

    private const char NoBreak = '×';

    /// <summary>
    /// The file is the one that was fetched, byte for byte.
    /// </summary>
    /// <remarks>
    /// <see cref="LineBreakProperty"/> pins the five UCD files its tables were derived from by
    /// digest, and this is the sixth: without it, a case could be edited out of the oracle and
    /// every assertion below would still pass. The digest is of the bytes as published, so it is
    /// checkable against <c>unicode.org</c> without this repo.
    /// </remarks>
    [Fact]
    public void The_committed_oracle_is_Unicodes_own_bytes()
    {
        byte[] bytes = File.ReadAllBytes(TextRepoPaths.FixtureFile(Fixture, "LineBreakTest.txt"));

        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant()
            .ShouldBe("ae7af38ceb2d34e8382b43f08abce0835b1d44aba3b98a1d17ea8f5252284376");
    }

    /// <summary>
    /// Every case in the file segments exactly as the file says it does.
    /// </summary>
    /// <remarks>
    /// One test rather than a theory with ten thousand rows: a theory would put every case's name
    /// into the TRX, and the count that matters is that <em>all</em> of them passed, which
    /// <see cref="The_oracle_carries_the_case_count_it_is_asserted_at"/> pins separately.
    /// </remarks>
    [Fact]
    public void Every_case_in_the_Unicode_conformance_file_breaks_where_it_says()
    {
        foreach (Case sample in Cases())
        {
            IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(sample.Text);

            Offsets(units).ShouldBe(sample.Breaks, sample.Line);
        }
    }

    /// <summary>
    /// The file carries the number of cases this suite believes it does.
    /// </summary>
    /// <remarks>
    /// The census half of the assertion above: a parser bug that silently dropped every case would
    /// leave a green run with nothing measured. Unicode 15.1.0's file has 10,274 cases; moving the
    /// Unicode version moves this number in the same commit as the tables.
    /// </remarks>
    [Fact]
    public void The_oracle_carries_the_case_count_it_is_asserted_at()
    {
        Cases().Count.ShouldBe(10274);
    }

    /// <summary>
    /// The units tile the case's text, in order and without gaps.
    /// </summary>
    /// <remarks>
    /// The assertion above compares break <em>positions</em>, which a segmenter could get right
    /// while returning units that overlap or skip text. This is the structural half, taken over the
    /// same ten thousand strings.
    /// </remarks>
    [Fact]
    public void Every_case_is_tiled_by_its_units()
    {
        foreach (Case sample in Cases())
        {
            IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(sample.Text);

            var rebuilt = new StringBuilder();
            int expected = 0;
            foreach (LineBreakUnit unit in units)
            {
                unit.Start.ShouldBe(expected, sample.Line);
                unit.Length.ShouldBeGreaterThan(0, sample.Line);
                rebuilt.Append(sample.Text, unit.Start, unit.Length);
                expected += unit.Length;
            }

            expected.ShouldBe(sample.Text.Length, sample.Line);
            rebuilt.ToString().ShouldBe(sample.Text, sample.Line);
        }
    }

    /// <summary>The break offsets a segmentation implies, in the file's own terms.</summary>
    /// <remarks>
    /// The file marks a break at the end of every case (LB3) and never at the start (LB2), so the
    /// positions to compare are each unit's end.
    /// </remarks>
    private static IReadOnlyList<int> Offsets(IReadOnlyList<LineBreakUnit> units) =>
        [.. units.Select(static unit => unit.Start + unit.Length)];

    private static List<Case> Cases()
    {
        var cases = new List<Case>();
        foreach (string raw in File.ReadLines(TextRepoPaths.FixtureFile(Fixture, "LineBreakTest.txt")))
        {
            int comment = raw.IndexOf('#', StringComparison.Ordinal);
            string line = (comment < 0 ? raw : raw[..comment]).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var text = new StringBuilder();
            var breaks = new List<int>();
            foreach (string token in line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Length == 1 && token[0] == Break)
                {
                    breaks.Add(text.Length);
                }
                else if (token.Length != 1 || token[0] != NoBreak)
                {
                    text.Append(char.ConvertFromUtf32(int.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                }
            }

            // The leading marker sits at offset 0 and is always ×; a ÷ there would be LB2 violated
            // by the file itself, so it is dropped rather than compared.
            if (breaks.Count > 0 && breaks[0] == 0)
            {
                breaks.RemoveAt(0);
            }

            cases.Add(new Case(raw.Trim(), text.ToString(), breaks));
        }

        return cases;
    }

    private sealed record Case(string Line, string Text, IReadOnlyList<int> Breaks);
}
