using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every <c>spec/fixtures/LAY/</c> fixture, held to the three things FS-03's Fixtures table promises
/// of all of them at once: that it has a golden unless the table marks it *assertions*, that the
/// golden is the canonical IR the engine produces from the committed workbook, and that two runs over
/// that workbook serialize alike.
/// </summary>
/// <remarks>
/// <para>
/// <b>The scope is the directory listing, not a list of names.</b> Each generator front owns a
/// regeneration class that writes its own fixtures and holds its own goldens, and every one of them
/// enumerates the fixtures <em>it</em> knows — so the union of those classes is not the directory,
/// and the difference is where the golden debt FS-03's Fixtures table used to record lived. Most of
/// those fixtures had their <c>input.xlsx</c> written by <c>Rendlio.Ooxml.Tests</c>' generator, an
/// assembly that references <c>Rendlio.Ooxml</c> and <c>Rendlio.Recalc</c> and <b>not</b>
/// <c>Rendlio.Layout</c>: it cannot run the engine, so it cannot write a layout golden, and it says
/// so itself ("their expectations live in <c>tests/Rendlio.Layout.Tests</c>"). The rest were written
/// by a generator on this side that wrote inputs and no golden. Either way no class enumerated them
/// <em>as a set that owes goldens</em>, so no per-generator census could see the debt and it stayed
/// unwritten for two months. This class reads the directory, so a fixture added tomorrow is in scope
/// the day its directory is, whichever assembly packs its bytes.
/// </para>
/// <para>
/// <b>The exemption is FS-03's own table and nothing else.</b> A directory with no
/// <c>expected.ir.json</c> is a finding unless its row carries the <c>*(assertions)*</c> marker the
/// table's own preamble defines — "unless marked *assertions* (targeted asserts instead of full
/// golden)". So waiving a golden is an edit to the FS, in the FS's own vocabulary, rather than a
/// silence in a fixture directory; and a row that gains the marker without gaining a reason fails
/// the FS module's own census instead. The reverse direction is checked too: a fixture the table
/// marks *assertions* and that carries a golden anyway is a table row that has gone stale.
/// </para>
/// <para>
/// <b>The double-run compare is over every fixture, not over the ones with goldens.</b> FS-03 §1 and
/// FS-00 §3 R4 make the stage a pure function of (model, options); a fixture whose expectations are
/// targeted assertions is as much a witness to that as one with a golden, and it is the cheaper half
/// of the two to run. Two full runs, each with its own parse, its own font resolver and its own
/// shaper — a determinism test over one object graph would assert that the <em>writer</em> is a
/// function, which <c>Rendlio.Ir.Tests</c> already owns.
/// </para>
/// </remarks>
public sealed partial class LayGoldenTests
{
    /// <summary>
    /// The LAY fixtures whose run grows a row through FS-03 §3.2, with why each is allowed to —
    /// the allow-list behind <see cref="A_LAY_fixture_grows_a_row_through_section_3_2_only_if_it_is_named_for_it"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this is pinned at all.</b> §3.2 step 4's padding is provisional under FS-03
    /// <b>OPEN-3</b>, so a <em>golden</em> that encodes a row §3.2 grew is re-baselined on the day
    /// that row closes — for a reason that has nothing to do with the section the fixture exists
    /// for. Which fixtures are in that position is therefore worth knowing, and it is exactly the
    /// kind of claim that rots: it is a property of every directory under <c>spec/fixtures/LAY/</c>
    /// — fifty of them as this is written, and the count is not what the claim rests on — held by
    /// no declaration, and one that
    /// changes whenever a workbook gains a wrapped cell or a larger font in a row with no `@ht`.
    /// FS-03's Fixtures section carried it as prose and the prose was <em>wrong</em> — it said none
    /// of them did — which is what this fact exists to have caught.
    /// </para>
    /// <para>
    /// <b>The distinction is the golden, not the growth.</b> Growing a row is §3.2 working;
    /// `row-auto-metrics` is the fixture that exists to grow rows and grows 41 of them. What makes
    /// it harmless there is that its golden is <em>waived</em> — its expectation is a ±0.75 pt
    /// tolerance, which a byte comparison cannot carry — so there are no committed bytes for OPEN-3
    /// to move. `indent-units` and `spill` each grow one row and each carry a golden, so each bakes
    /// one provisional height into committed bytes. Neither is this branch's to re-baseline: both
    /// goldens predate it, and re-authoring another section's fixture to dodge OPEN-3 would be a
    /// change to what that fixture pins.
    /// </para>
    /// </remarks>
    private static readonly Dictionary<string, string> GrowsARow = new(StringComparer.Ordinal)
    {
        ["LAY/indent-units"] =
            "one row (Indent!A3:E3) — its font row is Calibri 18, and a Carlito 18 line is taller "
            + "than the §3.1 default the row leaves it at. That is §3.2's FOURTH trigger, the one "
            + "with nothing in the markup that looks like a height: the cells hold single glyphs "
            + "and nothing wraps. Carries a golden, so OPEN-3 moves it.",
        ["LAY/spill"] =
            "one row (Edges!A7:J7) — A7 states wrapText, which is why §8.8 excludes it from the "
            + "spill walk, and wrapping to more than one line in a row that states no @ht is §3.2's "
            + "FIRST trigger. Carries a golden, so OPEN-3 moves it.",
        ["LAY/row-auto-metrics"] =
            "41 rows — this is the fixture §3.2 exists for. Its golden is waived (the expectation is "
            + "a ±0.75 pt tolerance), so there are no committed bytes for OPEN-3 to move.",
    };

    /// <summary>Every LAY fixture directory, in ordinal name order.</summary>
    public static TheoryData<string> Fixtures => [.. Directories()];

    /// <summary>Every LAY fixture directory that carries a committed golden.</summary>
    public static TheoryData<string> WithGoldens =>
        [.. Directories().Where(static fixture => File.Exists(LayoutEngineRun.GoldenPath(fixture)))];

    [Fact]
    public void Every_LAY_fixture_without_a_golden_is_one_FS_03s_table_marks_assertions()
    {
        Dictionary<string, bool> table = FixtureTable();

        var findings = new List<string>();
        foreach (string fixture in Directories())
        {
            string name = fixture["LAY/".Length..];
            if (!table.TryGetValue(name, out bool assertions))
            {
                findings.Add(
                    $"{fixture}: no row in the Fixtures table of any FS module that owns LAY fixtures");
                continue;
            }

            bool golden = File.Exists(LayoutEngineRun.GoldenPath(fixture));
            if (!golden && !assertions)
            {
                findings.Add(
                    $"{fixture}: no expected.ir.json, and its owning FS module's Fixtures table does not mark the row *(assertions)*");
            }

            if (golden && assertions)
            {
                findings.Add(
                    $"{fixture}: its owning FS module's Fixtures table marks the row *(assertions)* and the directory has a golden");
            }
        }

        findings.ShouldBeEmpty(
            "FS-03 and FS-19 both say every LAY fixture they list has a golden `expected.ir.json` \"unless "
            + "marked *assertions* (targeted asserts instead of full golden)\". Either write the "
            + "golden — RENDLIO_WRITE_FIXTURES=1 against the fixture's regeneration class, or "
            + "LayGoldenRegeneration for one with no generator — or mark the row in the owning module "
            + "and say in the fixture's README why a byte comparison cannot carry its expectation.");
    }

    [Theory]
    [MemberData(nameof(WithGoldens))]
    public void Every_committed_LAY_golden_is_the_canonical_IR_of_its_committed_workbook(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

        run.Canonical.ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7) — which is
        // what proves every text op's fontId addresses a face the document declares.
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(run.Result.Ir).Errors
            .Select(static error => error.ToString())
            .ShouldBeEmpty(fixture);
    }

    /// <summary>
    /// FS-03 §12's double-emission byte compare: two runs of the stage over one committed workbook
    /// serialize to the same canonical bytes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two parses, two resolvers, two shapers.</b> Each run builds its own <c>FontResolver</c> and
    /// its own <c>TextShaper</c> (<see cref="LayoutEngineRun.Layout(string)"/>), so this also pins
    /// that the <c>IrFontId</c>s a run assigns depend on the order the layers ask for faces and not
    /// on anything carried between runs — and that every layer's iteration order is a function of the
    /// workbook rather than of a hash seed, a dictionary's enumeration or an allocation address.
    /// </para>
    /// <para>
    /// It cannot see across hosts; the linux-x64 ↔ win-x64 compare is CI's lane. What it does see is
    /// a second reading inside one host, which is where a memoised page, a shared mutable op array or
    /// a set iterated in insertion order would show.
    /// </para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_runs_over_one_LAY_workbook_serialize_alike(string fixture)
    {
        // The text first, so a difference is readable — a byte[] mismatch on a hundred kilobytes
        // reports an index and nothing a reader can act on.
        LayoutEngineRunResult first = LayoutEngineRun.Layout(fixture);
        LayoutEngineRunResult second = LayoutEngineRun.Layout(fixture);

        IrJson.Write(second.Result.Ir).ShouldBe(IrJson.Write(first.Result.Ir), fixture);
        second.Canonical.ShouldBe(first.Canonical, fixture);
    }

    /// <summary>
    /// FS-03 §3.2's grown rows, held to <see cref="GrowsARow"/> in both directions — a fixture that
    /// starts growing one fails, and so does an allow-list entry that stops.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Read off the report rather than off the heights.</b> <c>RowAutoHeight.Grow</c> records
    /// <c>F-LAY-row-auto</c> only on the branch that actually raises a row, so the occurrence's
    /// presence <em>is</em> the question — a comparison of resolved heights against §3.1's defaults
    /// would re-implement §3.2 here to ask it, and would then agree with a §3.2 that had broken.
    /// </para>
    /// <para>
    /// The other direction is the one that keeps the reason honest. An allow-list entry whose
    /// fixture stopped growing is a stale exemption, and on a fixture that carries a golden it is
    /// also a golden that has quietly become OPEN-3-safe and should be described as such in FS-03's
    /// Fixtures section. Both readings are wrong to leave sitting.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void A_LAY_fixture_grows_a_row_through_section_3_2_only_if_it_is_named_for_it(string fixture)
    {
        bool grows = LayoutEngineRun.Layout(fixture).Mentions(Features.F_LAY_RowAuto);
        bool named = GrowsARow.TryGetValue(fixture, out string? reason);

        grows.ShouldBe(
            named,
            named
                ? $"{fixture} is on LayGoldenTests.GrowsARow (\"{reason}\") and no longer records an "
                    + "F-LAY-row-auto occurrence. Drop the entry — and if the fixture carries a golden, "
                    + "say in FS-03's Fixtures section that it is now OPEN-3-safe."
                : $"{fixture} grows a row through FS-03 §3.2 and is not named for it. If it carries an "
                    + "expected.ir.json, that golden now bakes a §3.2-computed height — step 4's padding "
                    + "is provisional under OPEN-3 — and will be re-baselined when that row closes. "
                    + "Either author the row's @ht with customHeight=\"1\" so §3.2 does not apply to it "
                    + "(§3.1: \"@ht is user-fixed\"), or add it to GrowsARow with the reason and update "
                    + "FS-03's Fixtures section, which names the fixtures in this position.");
    }

    /// <summary>
    /// Whether the owning module's Fixtures table requires this fixture to carry an <c>expected.ir.json</c> —
    /// the same reading <see cref="Every_LAY_fixture_without_a_golden_is_one_FS_03s_table_marks_assertions"/>
    /// enforces, exposed so that <see cref="LayGoldenRegeneration"/> writes exactly the set that
    /// census asks for and not one file more.
    /// </summary>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    /// <returns><see langword="true"/> when the table lists the row and does not mark it *assertions*.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fixture"/> is <see langword="null"/>.</exception>
    internal static bool OwesAGolden(string fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        return FixtureTable().TryGetValue(fixture["LAY/".Length..], out bool assertions) && !assertions;
    }

    /// <summary>
    /// The FS modules whose Fixtures tables list a <c>spec/fixtures/LAY/</c> directory.
    /// </summary>
    /// <remarks>
    /// A stated list rather than a scan of <c>docs/FS/</c>: a module that mentions a LAY fixture in
    /// prose does not own one, and a scan would read the mention as a row. When a third module takes
    /// a LAY directory, it is added here in the same change that moves the directory.
    /// </remarks>
    private static readonly string[] ModulesOwningLayFixtures =
    [
        "docs/FS/FS-03-layout-print.md",
        "docs/FS/FS-19-drawing-shapes.md",
    ];

    /// <summary>
    /// The Fixtures tables of every FS module that owns a <c>spec/fixtures/LAY/</c> directory, by
    /// fixture id, with whether the row carries the <c>*(assertions)*</c> marker.
    /// </summary>
    /// <remarks>
    /// <b>Two documents, because two modules own LAY fixtures.</b> FS-03 owned all of them until
    /// RE-1228 wrote FS-19, which took the five drawing-shape fixtures with it — so a census whose
    /// scope is the <em>directory listing</em> has to read whichever module's table owns each
    /// directory, and FS-03's alone would report five findings for five fixtures that are correctly
    /// listed somewhere else. The union is asserted disjoint: a fixture listed by both modules is an
    /// ownership question, and a silent last-one-wins would hide it.
    /// </remarks>
    private static Dictionary<string, bool> FixtureTable()
    {
        Dictionary<string, bool> rows = [];
        foreach (string module in ModulesOwningLayFixtures)
        {
            foreach ((string id, bool assertions) in FixtureTableOf(module))
            {
                rows.ContainsKey(id).ShouldBeFalse(
                    $"'{id}' is listed by more than one FS module's Fixtures table; exactly one owns it");
                rows[id] = assertions;
            }
        }

        return rows;
    }

    /// <summary>One module's Fixtures table, by fixture id, with its <c>*(assertions)*</c> marker.</summary>
    private static Dictionary<string, bool> FixtureTableOf(string module)
    {
        string document = RepoPaths.Text(module);
        int start = document.IndexOf("\n## Fixtures", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"{module} no longer has a Fixtures section");
        int end = document.IndexOf("\n## Traceability", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"{module}'s Fixtures section no longer ends at Traceability");

        Dictionary<string, bool> rows = [];
        foreach (string line in document[start..end].Split('\n'))
        {
            Match row = TableRow().Match(line.Trim());
            if (!row.Success)
            {
                continue;
            }

            rows[row.Groups["id"].Value] = row.Groups["marker"].Success;
        }

        rows.ShouldNotBeEmpty($"{module}'s Fixtures table parsed to no rows");
        return rows;
    }

    private static IEnumerable<string> Directories() =>
        Directory.EnumerateDirectories(RepoPaths.File("spec/fixtures/LAY"))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .Select(static name => "LAY/" + name);

    /// <summary>
    /// One data row of the Fixtures table: the fixture id in the first cell, and the marker where the
    /// row carries one. The header and the separator do not match — neither's first cell is a fixture
    /// id — so the table needs no line counting.
    /// </summary>
    [GeneratedRegex(
        @"^\|\s*(?<id>[a-z0-9]+(?:-[a-z0-9]+)*)\s*(?<marker>\*\(assertions\)\*)?\s*\|",
        RegexOptions.CultureInvariant)]
    private static partial Regex TableRow();
}
