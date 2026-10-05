using System.IO.Compression;
using System.Text.RegularExpressions;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>STY/theme-sysclr-no-lastclr</c>, the fixture that resolved FS-01 OPEN-6, read through the
/// real container guards, the real part graph and the real <see cref="ThemeReader"/>.
/// </summary>
/// <remarks>
/// <para>The fixture's own README deferred its assertions 1, 2, 4, 5 and 6 to "when theme-colour
/// resolution lands", which is here. Assertion 3 — that a slot resolves identically as a fill
/// <c>fgColor</c> and as a font <c>color</c> — still waits for a reader of <c>styles.xml</c>, and is
/// the styles-core child's.</para>
/// <para>Every expectation is read out of the committed theme part rather than hard-coded, the same
/// discipline <see cref="Fs01ProbeFixturePackageTests"/> states: the slot's <c>@val</c> comes from
/// the file and its expected colour from §6.7.2's pinned table, which
/// <see cref="Fs01ColorTableTests"/> pins against the FS document in turn. So a fixture regenerated
/// with different slots is still checked against what it actually says.</para>
/// </remarks>
public sealed partial class SysClrFixtureTests
{
    private const string Fixture = "STY/theme-sysclr-no-lastclr";
    private const string OutOfEnumWorkbook = "input-out-of-enum.xlsx";
    private const string OutOfEnumValue = "notARealColour";

    /// <summary>The two workbooks whose every slot is a name §6.7.2's table holds.</summary>
    public static TheoryData<string> ValidWorkbooks => new() { "input.xlsx", "input-rare-names.xlsx" };

    /// <summary>All three, including the one Excel refuses to open.</summary>
    public static TheoryData<string> AllWorkbooks =>
        new() { "input.xlsx", "input-rare-names.xlsx", OutOfEnumWorkbook };

    [Theory]
    [MemberData(nameof(ValidWorkbooks))]
    public void Every_sysClr_slot_resolves_through_the_pinned_table(string workbook)
    {
        // README assertion 1. Rendlio must NOT read the host system palette — determinism is
        // normative (FS-00 §3 R4) — so this compares the reader's output to §6.7.2's pinned constants
        // and not to whatever Windows theme the test host happens to run.
        ThemeRunResult run = ThemeRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), workbook));
        run.Theme.ShouldNotBeNull();

        SchemeSlot[] slots = [.. Slots(workbook).Where(static slot => slot.IsSystem)];

        slots.Length.ShouldBeGreaterThan(4, workbook);
        foreach (SchemeSlot slot in slots)
        {
            ThemeColors.TryGetSystemColor(slot.Value, out Rgba expected).ShouldBeTrue(slot.Value);
            run.Theme.Color(slot.Slot).ShouldBe(expected, $"{workbook} {slot.Name} = {slot.Value}");
        }

        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse(workbook);
        run.Has(ParseWarnings.MalformedOptionalPart).ShouldBeFalse(workbook);
    }

    [Theory]
    [MemberData(nameof(AllWorkbooks))]
    public void A_present_lastClr_is_ignored(string workbook)
    {
        // README assertion 2, and the half of OPEN-6 that reversed the previously-documented rule:
        // @val decides even when @lastClr is present and disagrees.
        ThemeRunResult run = ThemeRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), workbook));
        run.Theme.ShouldNotBeNull();

        SchemeSlot[] disagreeing =
        [
            .. Slots(workbook).Where(static slot => slot.LastColor is not null),
        ];

        disagreeing.Length.ShouldBeGreaterThan(0, workbook);
        foreach (SchemeSlot slot in disagreeing)
        {
            Rgba.TryParseRgb(slot.LastColor!, out Rgba lastColor).ShouldBeTrue(slot.LastColor);
            ThemeColors.TryGetSystemColor(slot.Value, out Rgba fromVal);

            // The fixture only carries @lastClr values that disagree with their @val, which is what
            // makes this falsifiable at all.
            fromVal.ShouldNotBe(lastColor, $"{workbook} {slot.Name}");
            run.Theme.Color(slot.Slot).ShouldBe(fromVal, $"{workbook} {slot.Name}");
        }
    }

    [Theory]
    [MemberData(nameof(AllWorkbooks))]
    public void The_srgbClr_tripwires_resolve_to_their_literal_values(string workbook)
    {
        // README assertion 4's first half. These four slots are the fixture's proof that the theme
        // parsed at all: lose them and every sysClr reading above stops being falsifiable.
        ThemeRunResult run = ThemeRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), workbook));
        run.Theme.ShouldNotBeNull();

        SchemeSlot[] tripwires = [.. Slots(workbook).Where(static slot => !slot.IsSystem)];

        tripwires.Length.ShouldBe(4, workbook);
        foreach (SchemeSlot slot in tripwires)
        {
            Rgba.TryParseRgb(slot.Value, out Rgba expected).ShouldBeTrue(slot.Value);
            run.Theme.Color(slot.Slot).ShouldBe(expected, $"{workbook} {slot.Name}");
        }
    }

    [Theory]
    [MemberData(nameof(AllWorkbooks))]
    public void The_dk_lt_swap_holds_over_the_fixtures_own_slots(string workbook)
    {
        // README assertion 4's second half: @theme 0 maps to lt1 and 1 to dk1. Asserted through the
        // full ladder, against the two slots the file itself declares.
        ThemeRunResult run = ThemeRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), workbook));
        run.Theme.ShouldNotBeNull();

        Resolve(run.Theme, 0).ShouldBe(run.Theme.Color(ThemeColorSlot.Light1));
        Resolve(run.Theme, 1).ShouldBe(run.Theme.Color(ThemeColorSlot.Dark1));
        Resolve(run.Theme, 2).ShouldBe(run.Theme.Color(ThemeColorSlot.Light2));
        Resolve(run.Theme, 3).ShouldBe(run.Theme.Color(ThemeColorSlot.Dark2));

        // Not vacuous: lt1 and dk1 must actually differ in this file, or the swap would be
        // unobservable.
        run.Theme.Color(ThemeColorSlot.Light1).ShouldNotBe(run.Theme.Color(ThemeColorSlot.Dark1), workbook);
    }

    [Fact]
    public void The_out_of_enum_workbook_renders_with_the_substitution_reported()
    {
        // README assertion 5. This is the deliberate deviation: Excel refuses to open this file
        // outright, and Rendlio renders it — so the substitution must be reported, never silent.
        ThemeRunResult run = ThemeRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), OutOfEnumWorkbook));

        SchemeSlot[] outOfEnum =
        [
            .. Slots(OutOfEnumWorkbook)
                .Where(static slot => string.Equals(slot.Value, OutOfEnumValue, StringComparison.Ordinal)),
        ];

        outOfEnum.Length.ShouldBe(2);
        run.Theme.ShouldNotBeNull();
        run.Fault.ShouldBeNull();

        foreach (SchemeSlot slot in outOfEnum)
        {
            run.Theme.Color(slot.Slot).ShouldBe(Rgba.Black, slot.Name);
        }

        run.Count(ParseWarnings.InvalidColour).ShouldBe(2);
        run.Report.Warnings
            .Where(static warning => string.Equals(warning.Code, ParseWarnings.InvalidColour, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe(
                [
                    .. outOfEnum.Select(static slot =>
                        $"Invalid colour on clrScheme/{slot.Name}/sysClr; default substituted."),
                ],
                ignoreOrder: true);

        // §7's status policy: the slot still resolves and the workbook still prints, inexactly.
        run.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Approximated).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(AllWorkbooks))]
    public void The_same_bytes_read_the_same_twice(string workbook)
    {
        // README assertion 6, which is the one that would catch a system-palette read: this test
        // cannot change the host's Windows theme, but a reader that consulted it would still have to
        // produce values outside §6.7.2's table, which the assertions above already refuse.
        string path = Path.Combine(RepoPaths.Fixture(Fixture), workbook);

        ThemeRunResult first = ThemeRun.BuildFile(path);
        ThemeRunResult second = ThemeRun.BuildFile(path);

        first.Theme.ShouldNotBeNull();
        second.Theme.ShouldNotBeNull();
        second.Theme.Slots.ShouldBe(first.Theme.Slots);
        second.Theme.MajorLatinTypeface.ShouldBe(first.Theme.MajorLatinTypeface);
        second.Report.Warnings.Select(static warning => warning.Message)
            .ShouldBe(first.Report.Warnings.Select(static warning => warning.Message));
    }

    /// <summary>One <c>a:clrScheme</c> slot as the committed theme part declares it.</summary>
    /// <param name="Name">The element's local name, e.g. <c>accent1</c>.</param>
    /// <param name="Slot">The slot it addresses.</param>
    /// <param name="IsSystem">Whether it is an <c>a:sysClr</c> rather than an <c>a:srgbClr</c>.</param>
    /// <param name="Value">The <c>@val</c>: a system-colour name, or six hex digits.</param>
    /// <param name="LastColor">The <c>@lastClr</c>, or <see langword="null"/> when absent.</param>
    private sealed record SchemeSlot(
        string Name,
        ThemeColorSlot Slot,
        bool IsSystem,
        string Value,
        string? LastColor);

    private static Rgba? Resolve(ResolvedTheme theme, int themeIndex) =>
        ColorResolver.Resolve(
            new ColorAttributes(null, null, themeIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), null, null),
            ColorContext.TextOrBorder,
            theme,
            IndexedPalette.Default)
            .Color;

    /// <summary>
    /// The twelve slots of one workbook's <c>a:clrScheme</c>, read out of the committed bytes so the
    /// assertions are about the fixture rather than about this file.
    /// </summary>
    private static SchemeSlot[] Slots(string workbook)
    {
        string theme = Part(workbook, "xl/theme/theme1.xml");
        int start = theme.IndexOf("<a:clrScheme", StringComparison.Ordinal);
        int end = theme.IndexOf("</a:clrScheme>", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, workbook);
        end.ShouldBeGreaterThan(start, workbook);

        SchemeSlot[] slots =
        [
            .. SlotElement().Matches(theme[start..end]).Select(static match => new SchemeSlot(
                match.Groups["slot"].Value,
                ThemeSlotNames.Of(match.Groups["slot"].Value),
                string.Equals(match.Groups["kind"].Value, "sysClr", StringComparison.Ordinal),
                match.Groups["val"].Value,
                match.Groups["last"].Success ? match.Groups["last"].Value : null)),
        ];

        // The slice must still hold the whole scheme, or a shrunken fixture would quietly narrow
        // every theory above.
        slots.Length.ShouldBe(ResolvedTheme.SlotCount, workbook);
        return slots;
    }

    private static string Part(string workbook, string partName)
    {
        using ZipArchive archive = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(Fixture), workbook));
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException($"{Fixture}/{workbook} has no '{partName}'.");
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>One slot element: <c>&lt;a:accent1&gt;&lt;a:sysClr val="x" lastClr="y"/&gt;&lt;/a:accent1&gt;</c>.</summary>
    [GeneratedRegex(
        """<a:(?<slot>[A-Za-z0-9]+)><a:(?<kind>srgbClr|sysClr) val="(?<val>[^"]+)"(?: lastClr="(?<last>[^"]+)")?/></a:\k<slot>>""",
        RegexOptions.ExplicitCapture)]
    private static partial Regex SlotElement();
}
