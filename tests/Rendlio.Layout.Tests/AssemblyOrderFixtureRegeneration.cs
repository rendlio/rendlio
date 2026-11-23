using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for FS-03 §12's fixture, and the checks that keep the committed
/// workbook, its golden and <see cref="AssemblyOrderFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="RotationFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~AssemblyOrderFixtureRegeneration</code>
/// then review the diff against §12's nine numbered lines, re-probe <c>spec/excel-verdicts.json</c>
/// for the workbook, and commit. <b><c>-f net10.0</c> is not optional</b>: this project multi-targets,
/// and without it two test hosts write one <c>input.xlsx</c> concurrently with two runtimes' deflate
/// tables.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry. <see cref="LayGoldenTests"/> is what holds every LAY golden to that afterwards, this one
/// included; what is here is the writing and the declaration checks a shared census cannot make.
/// </para>
/// </remarks>
public sealed class AssemblyOrderFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_assembly_order_fixture_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in AssemblyOrderFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in AssemblyOrderFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), AssemblyOrderFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in AssemblyOrderFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(AssemblyOrderFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>
    /// Every <c>cellXfs</c> index and every <c>fills</c> slot the generator names resolves, through
    /// the real FS-01 style read, to the record it declared beside the markup.
    /// </summary>
    /// <remarks>
    /// The declaration is two spellings of one thing — a record and an element — and this is what
    /// keeps them one. Without it the generator could state <c>patternType="none"</c> in the markup,
    /// declare a solid in the record, and pass every assertion below by asserting the wrong colour
    /// consistently.
    /// </remarks>
    [Fact]
    public void Every_declared_style_record_is_what_the_style_read_resolves()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(AssemblyOrderFixtures.AssemblyOrder);

        IReadOnlyList<CellFormat> formats = AssemblyOrderFixtures.Formats();
        for (int index = 0; index < formats.Count; index++)
        {
            parse.Styles.Resolve(index).ShouldBe(formats[index], $"cellXfs[{index}]");
        }

        parse.Styles.Fills.ShouldBe(AssemblyOrderFixtures.FillTable());
    }

    /// <summary>The named <c>…Xf</c> constants address the rows they claim to.</summary>
    /// <remarks>
    /// <c>AssemblyOrderFixtures.CellFormats</c> is positional, so a row inserted above one of these
    /// would renumber every cell that addresses it and the workbook would still be valid markup.
    /// This is the one assertion that would notice.
    /// </remarks>
    [Fact]
    public void Each_named_index_states_what_its_name_claims()
    {
        IReadOnlyList<CellFormat> formats = AssemblyOrderFixtures.Formats();
        IReadOnlyList<Fill> fills = AssemblyOrderFixtures.FillTable();

        // The unstyled default paints nothing, which is what makes the three filled sites the only
        // three: a default that painted would fill every cell of the page and hide the difference.
        formats[AssemblyOrderFixtures.PlainXf].FillId.ShouldBe(0);
        fills[formats[AssemblyOrderFixtures.PlainXf].FillId].M1Solid.ShouldBeNull();
        formats[AssemblyOrderFixtures.PlainXf].BorderId.ShouldBe(0);
        formats[AssemblyOrderFixtures.PlainXf].Alignment.TextRotation.ShouldBe(0);

        fills[formats[AssemblyOrderFixtures.FillXf].FillId].M1Solid
            .ShouldBe(AssemblyOrderFixtures.FillColor);
        formats[AssemblyOrderFixtures.FillXf].BorderId.ShouldBe(0);

        fills[formats[AssemblyOrderFixtures.MergeXf].FillId].M1Solid
            .ShouldBe(AssemblyOrderFixtures.FillColor);
        formats[AssemblyOrderFixtures.MergeXf].BorderId.ShouldBe(1);

        formats[AssemblyOrderFixtures.AngledXf].Alignment.TextRotation
            .ShouldBe(AssemblyOrderFixtures.AngledRotation);
        formats[AssemblyOrderFixtures.AngledXf].FillId.ShouldBe(0);
    }

    /// <summary>
    /// Every content row of the committed workbook carries <c>@customHeight="1"</c> with an explicit
    /// <c>@ht</c>, so no height in this golden is one FS-03 §3.2 measured.
    /// </summary>
    /// <remarks>
    /// <b>This is the fixture's own guard against a re-baseline it has no stake in.</b> §3.2 step 4's
    /// padding is provisional under FS-03 <b>OPEN-3</b>, so a row this golden let §3.2 measure would
    /// move the whole op stream — every <c>y</c>, every baseline, the page count — on the day that
    /// row closes, for a reason that is not a page-assembly change at all. §3.2 applies only "when
    /// <c>customHeight</c> is false" and §3.1 makes a stated <c>@ht</c> "user-fixed: use it exactly",
    /// so a row that states both is immune by construction. Asserted off the parsed model rather than
    /// off the generator's records, because it is the committed bytes that the engine reads.
    /// </remarks>
    [Fact]
    public void Every_content_row_fixes_its_own_height()
    {
        Sheet sheet = LayoutFixtureRun.Read(AssemblyOrderFixtures.AssemblyOrder).Workbook.Sheets.ShouldHaveSingleItem();

        sheet.Rows.ShouldNotBeEmpty();
        foreach (Row row in sheet.Rows)
        {
            row.CustomHeight.ShouldBeTrue($"row {row.Index1}");
            row.HeightPt.ShouldNotBeNull($"row {row.Index1}");
        }

        // And the row the sheet does not state, which is the styled column's evidence: it has no
        // cell, so §3.2 has nothing to measure it by either.
        sheet.Rows.Select(static row => row.Index1)
            .ShouldNotContain(AssemblyOrderFixtures.UnstatedRow);
    }

    /// <summary>
    /// The ledger row's evidence counts the inline strings the committed sheet actually states.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>spec/excel-verdicts.json</c>'s row for this workbook describes the bytes it hash-pins,
    /// and that description counted <b>six</b> inline-string cells while the sheet has stated seven
    /// since the fixture was written (RE-1071). Nothing in the tree could catch it:
    /// <c>fixture-verdicts check</c> validates a row's shape, its <c>sha256</c>, and that an
    /// evidence string is present and is not the probe's TODO placeholder — never its prose. So the
    /// count sat wrong and inert beside a hash that was right, which is the one combination no
    /// existing gate here can see.
    /// </para>
    /// <para>
    /// Both sides are read out of the tree: the count off the committed part, the cardinal out of
    /// the row. A fixture that legitimately gains a cell therefore passes as soon as the prose
    /// follows the bytes, and only a half-finished edit reddens — the same shape, and the same
    /// reason, as <c>Fs04FixtureWiringTests</c>'s citation pins. The count is taken off the
    /// package rather than off <see cref="AssemblyOrderFixtures"/>'s own <c>Text</c> calls because
    /// it is the committed bytes the row hash-pins and a reader opens; counting the generator's
    /// calls would let the two drift together and still agree.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_ledger_row_counts_the_inline_strings_the_committed_sheet_states()
    {
        // The row's number is spelled, not written in digits, because its prose is addressed to a
        // person opening the package beside it. So this reads the word and compares an int.
        Dictionary<string, int> cardinals = new(StringComparer.Ordinal)
        {
            ["one"] = 1,
            ["two"] = 2,
            ["three"] = 3,
            ["four"] = 4,
            ["five"] = 5,
            ["six"] = 6,
            ["seven"] = 7,
            ["eight"] = 8,
            ["nine"] = 9,
            ["ten"] = 10,
            ["eleven"] = 11,
            ["twelve"] = 12,
        };

        string sheet = LayoutFixtureRun.Part(
            AssemblyOrderFixtures.AssemblyOrder,
            "xl/worksheets/sheet1.xml");
        int inSheet = Regex.Count(sheet, @"t=""inlineStr""", RegexOptions.None);

        // Non-vacuous first: a part read from the wrong entry, or a writer that moved its strings
        // into a sharedStrings table, would leave this at zero and then agree with any prose.
        inSheet.ShouldBeGreaterThan(0, "the committed sheet states no inline string at all");

        // Every one of them carries its text inline, which is what makes the cardinal a count of
        // cells a reader can see rather than of type attributes.
        Regex.Count(sheet, "<is>", RegexOptions.None).ShouldBe(inSheet, "<is> elements");

        Match counted = Regex.Match(
            LedgerEvidence(AssemblyOrderFixtures.AssemblyOrder),
            @"(?<cardinal>[A-Za-z]+) inline-string cells",
            RegexOptions.None);
        counted.Success.ShouldBeTrue(
            "the ledger row no longer counts this sheet's inline-string cells — restate the "
            + "number rather than dropping it, because a stated number is a claim");

        string cardinal = counted.Groups["cardinal"].Value;
        cardinals.ContainsKey(cardinal)
            .ShouldBeTrue($"'{cardinal}' is not a cardinal this assertion can read");
        cardinals[cardinal].ShouldBe(
            inSheet,
            "spec/excel-verdicts.json counts '" + cardinal + "' inline-string cells; the committed "
            + "xl/worksheets/sheet1.xml states "
            + inSheet.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The evidence prose of the ledger row naming a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The row's evidence pointer.</returns>
    private static string LedgerEvidence(string fixture)
    {
        const string ledger = "spec/excel-verdicts.json";

        string path = "spec/fixtures/" + fixture + "/input.xlsx";
        using var rows = JsonDocument.Parse(LayoutRepoPaths.Doc(ledger));

        foreach (JsonElement row in rows.RootElement.GetProperty("workbooks").EnumerateArray())
        {
            if (string.Equals(row.GetProperty("path").GetString(), path, StringComparison.Ordinal))
            {
                return row.GetProperty("evidence").GetString() ?? "";
            }
        }

        throw new InvalidOperationException($"{ledger} has no row for '{path}'.");
    }
}
