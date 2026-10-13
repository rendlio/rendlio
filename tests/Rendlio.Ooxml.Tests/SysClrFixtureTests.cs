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
/// <c>fgColor</c> and as a font <c>color</c> — waited on a reader of <c>styles.xml</c>; that reader
/// is <see cref="StyleTableReader"/>, so
/// <see cref="A_slot_resolves_the_same_as_a_fill_and_as_a_font_colour"/> reads the paired rows
/// through it and all six of the README's assertions now run.</para>
/// <para>Every expectation is read out of the committed parts rather than hard-coded, the same
/// discipline <see cref="Fs01ProbeFixturePackageTests"/> states: the slot's <c>@val</c> comes from
/// the theme part and its expected colour from §6.7.2's pinned table, which
/// <see cref="Fs01ColorTableTests"/> pins against the FS document in turn, and assertion 3's
/// fill-to-font pairing comes from the <c>@theme</c> attributes of the style part. So a fixture
/// regenerated with different slots, or with the same slots in another order, is still checked
/// against what it actually says.</para>
/// </remarks>
public sealed partial class SysClrFixtureTests
{
    private const string Fixture = "STY/theme-sysclr-no-lastclr";

    /// <summary>The only one of the three whose <c>styles.xml</c> carries the paired rows.</summary>
    private const string PairedWorkbook = "input.xlsx";

    private const string RareNamesWorkbook = "input-rare-names.xlsx";
    private const string OutOfEnumWorkbook = "input-out-of-enum.xlsx";
    private const string OutOfEnumValue = "notARealColour";

    /// <summary>The two workbooks whose every slot is a name §6.7.2's table holds.</summary>
    public static TheoryData<string> ValidWorkbooks => new() { PairedWorkbook, RareNamesWorkbook };

    /// <summary>All three, including the one Excel refuses to open.</summary>
    public static TheoryData<string> AllWorkbooks =>
        new() { PairedWorkbook, RareNamesWorkbook, OutOfEnumWorkbook };

    /// <summary>One row per <c>@theme</c> index the paired rows use — §6.7.2's whole table.</summary>
    public static TheoryData<int> ThemeIndexes => new(Enumerable.Range(0, ResolvedTheme.SlotCount));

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
    [MemberData(nameof(ThemeIndexes))]
    public void A_slot_resolves_the_same_as_a_fill_and_as_a_font_colour(int themeIndex)
    {
        // README assertion 3 — the one this fixture carried rows for and nothing read, because it
        // needed a reader of xl/styles.xml. StyleTableReader is that reader, so the run here is
        // StyleRun's rather than ThemeRun's: the pairing lives in the style part, where input.xlsx
        // names every slot twice — once as a solid fill's fgColor (row 2) and once as a font colour
        // (row 3).
        //
        // The half of each path that is not shared is the drafting: FillReader.ReadPattern captures
        // the fgColor child, StyleTableReader.ReadFont captures the font's color child, and each
        // files its resolved colour on its own table row — while ColorReader and ColorResolver below
        // them are one implementation. So this catches one side capturing the wrong child, dropping
        // it, or landing it against the wrong index; and because the expectation is neither path's
        // answer but the committed theme part's own declaration resolved through §6.7.2's pinned
        // table, it also catches both drifting together through the shared ladder.
        //
        // It does not pin a ColorContext divergence. Both paths pass TextOrBorder — deliberately,
        // and ColorContext's own doc groups a font colour with a fill's fgColor for it — and the
        // context enters the ladder only at DefaultFor and at palette index 64, so a resolvable
        // @theme never consults it. Every row here resolves, so pinning a context default would
        // need a row whose colour is absent or unresolvable, and this fixture carries none.
        StyleRunResult run = StyleRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), PairedWorkbook));

        run.Fault.ShouldBeNull();
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();

        (IReadOnlyDictionary<int, Rgba> fills, IReadOnlyDictionary<int, Rgba> fonts) = PairedSlots(run);
        ThemeColorSlot slot = ThemeColors.ThemeIndexSlots[themeIndex];
        string name = ThemeSlotNames.NameOf(slot);
        Rgba expected = PinnedValue(slot);

        fills[themeIndex].ShouldBe(expected, name);
        fonts[themeIndex].ShouldBe(expected, name);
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

    /// <summary>
    /// The paired declarations of <see cref="PairedWorkbook"/>'s <c>styles.xml</c>: every solid
    /// fill's <c>fgColor</c> and every font <c>color</c>, each keyed by the <c>@theme</c> index the
    /// committed part gives it rather than by its position in the table. The other two workbooks each
    /// declare a single colourless font and so carry no rows for this assertion.
    /// </summary>
    /// <remarks>
    /// The keys are read out of the bytes for the reason the colours are: a fixture regenerated with
    /// the same slots in another order is then simply followed, and one that dropped a slot,
    /// declared one twice or re-typed one as <c>@rgb</c> fails naming the slot rather than as a
    /// colour that does not match. Lining the reader's lists up with those keys by position is the
    /// part's own contract and not an assumption — <c>fills</c> and <c>fonts</c> are addressed by
    /// <c>fillId</c> and <c>fontId</c>, which are document positions.
    /// </remarks>
    private static (IReadOnlyDictionary<int, Rgba> Fills, IReadOnlyDictionary<int, Rgba> Fonts) PairedSlots(
        StyleRunResult run)
    {
        string styles = Part(PairedWorkbook, "xl/styles.xml");

        IReadOnlyDictionary<int, Rgba> fills = KeyedByThemeIndex(
            DeclaredThemeIndexes(styles, "fills", SolidForegroundColor()),
            [
                .. run.Table.Fills.OfType<Fill.Pattern>()
                    .Where(static fill => fill.Type == PatternType.Solid)
                    .Select(static fill => fill.Foreground),
            ]);

        IReadOnlyDictionary<int, Rgba> fonts = KeyedByThemeIndex(
            DeclaredThemeIndexes(styles, "fonts", FontColor()),
            [
                .. run.Table.Fonts
                    .Where(static font => font.Color is not null)
                    .Select(static font => font.Color!.Value),
            ]);

        // Not one colour twelve times over, or the equality would also hold for a reader that never
        // read @theme at all.
        fills.Values.Distinct().Count().ShouldBeGreaterThan(1);

        return (fills, fonts);
    }

    /// <summary>
    /// The <c>@theme</c> index of every colour the named style table declares, in document order.
    /// </summary>
    /// <remarks>
    /// Each match has to carry <c>@theme</c>, nothing besides it, and no index twice: theme
    /// references are what this fixture is for, and one regenerated with an <c>@rgb</c> or a
    /// <c>@tint</c> in the same place would otherwise slide past the pairing as a shorter list.
    /// </remarks>
    private static int[] DeclaredThemeIndexes(string styles, string table, Regex color)
    {
        int start = styles.IndexOf("<" + table, StringComparison.Ordinal);
        int end = styles.IndexOf("</" + table + ">", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, table);
        end.ShouldBeGreaterThan(start, table);

        MatchCollection declared = color.Matches(styles[start..end]);
        foreach (Match match in declared)
        {
            match.Groups["attribute"].Value.ShouldBe("theme", table);
        }

        int[] indexes =
        [
            .. declared.Select(static match =>
                int.Parse(match.Groups["value"].Value, System.Globalization.CultureInfo.InvariantCulture)),
        ];

        indexes.Distinct().Count().ShouldBe(indexes.Length, table);
        return indexes;
    }

    /// <summary>
    /// One half of the pairing: what the part declares, lined up with what the reader resolved.
    /// </summary>
    /// <remarks>
    /// The slots have to come out whole and each exactly once, or a shrunken or duplicated fixture
    /// would leave a theory row asserting nothing.
    /// </remarks>
    private static Dictionary<int, Rgba> KeyedByThemeIndex(int[] declared, Rgba[] resolved)
    {
        resolved.Length.ShouldBe(declared.Length);

        var keyed = new Dictionary<int, Rgba>(declared.Length);
        foreach ((int slot, Rgba color) in declared.Zip(resolved))
        {
            keyed.Add(slot, color);
        }

        keyed.Keys.Order().ShouldBe(Enumerable.Range(0, ResolvedTheme.SlotCount));
        return keyed;
    }

    /// <summary>
    /// What §6.7.2 pins for a slot, given what the committed theme part declares it as: the table's
    /// value for an <c>a:sysClr</c> name, or the literal of an <c>a:srgbClr</c> tripwire.
    /// </summary>
    private static Rgba PinnedValue(ThemeColorSlot slot)
    {
        SchemeSlot declared = Slots(PairedWorkbook).Single(one => one.Slot == slot);
        if (declared.IsSystem)
        {
            ThemeColors.TryGetSystemColor(declared.Value, out Rgba fromTable).ShouldBeTrue(declared.Value);
            return fromTable;
        }

        Rgba.TryParseRgb(declared.Value, out Rgba literal).ShouldBeTrue(declared.Value);
        return literal;
    }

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

    /// <summary>One font's colour: <c>&lt;color theme="3"/&gt;</c>.</summary>
    [GeneratedRegex("""<color (?<attribute>[A-Za-z]+)="(?<value>[^"]+)"/>""", RegexOptions.ExplicitCapture)]
    private static partial Regex FontColor();

    /// <summary>A solid pattern fill's foreground: <c>&lt;fgColor theme="3"/&gt;</c>.</summary>
    [GeneratedRegex(
        """<patternFill patternType="solid"><fgColor (?<attribute>[A-Za-z]+)="(?<value>[^"]+)"/>""",
        RegexOptions.ExplicitCapture)]
    private static partial Regex SolidForegroundColor();

    /// <summary>One slot element: <c>&lt;a:accent1&gt;&lt;a:sysClr val="x" lastClr="y"/&gt;&lt;/a:accent1&gt;</c>.</summary>
    [GeneratedRegex(
        """<a:(?<slot>[A-Za-z0-9]+)><a:(?<kind>srgbClr|sysClr) val="(?<val>[^"]+)"(?: lastClr="(?<last>[^"]+)")?/></a:\k<slot>>""",
        RegexOptions.ExplicitCapture)]
    private static partial Regex SlotElement();
}
