using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/rich-text-escapes</c> — FS-01 §5's shared and inline strings, the
/// <c>_xHHHH_</c> escape grammar, the <c>rPr</c> mapping, W2009 and W2010. Every expectation is
/// the one the fixture's <c>README.md</c> states.
/// </summary>
public sealed class RichTextFixtureTests
{
    /// <summary>
    /// What <see cref="Snapshot"/> joins its lines with. Any separator would do; this is the
    /// one <c>WorkbookReaderContractTests</c> already joins its own snapshot with.
    /// </summary>
    private const string Separator = " / ";

    /// <summary>
    /// A run that states a property and none of the nine members (§5): nothing from the cell's font.
    /// The workbook has no styles, so no first font to give a typeface and a size either.
    /// </summary>
    private static RunProperties Plain { get; } =
        new(null, null, false, false, UnderlineKind.None, false, VertAlignKind.Baseline, Rgba.Black, null)
        {
            ColorKind = FontColorKind.Automatic,
        };

    public static TheoryData<string> Cases
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (ParseFixtures.StringSpec entry in ParseFixtures.RichTextStrings)
            {
                data.Add(entry.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_shared_string_decodes_to_the_runs_FS_01_5_states(string name)
    {
        RichTextRunResult result = Read();
        int index = ParseFixtures.RichTextIndexOf(name);

        // Byte-exact, run by run: half of these cases differ from their input by one character,
        // and a ShouldContain would pass for most of them without decoding anything.
        result.Runs(index).ShouldBe(ParseFixtures.RichTextStrings[index].ExpectedRuns, name);
    }

    [Fact]
    public void The_actual_entry_count_is_used_and_not_the_declared_one()
    {
        RichTextRunResult result = Read();

        // The fixture's sst declares count="3" uniqueCount="2" (§3: both ignored).
        result.Strings.Count.ShouldBe(ParseFixtures.RichTextStrings.Count);
        result.Strings.Count.ShouldBe(16);
    }

    [Fact]
    public void A_run_carrying_every_property_maps_all_nine_members()
    {
        RichTextRunResult result = Read();
        RichText text = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextRuns)];

        text.Runs.Count.ShouldBe(2);
        RunProperties properties = text.Runs[0].Props.ShouldNotBeNull();
        properties.FontName.ShouldBe("Consolas");
        properties.SizePt.ShouldBe(ParseFixtures.RichTextRunSizePt);
        properties.Bold.ShouldBe(true);
        properties.Italic.ShouldBe(true);
        properties.Underline.ShouldBe(UnderlineKind.Double);
        properties.Strike.ShouldBe(true);
        properties.VertAlign.ShouldBe(VertAlignKind.Superscript);
        properties.Color.ShouldBe(Rgba.FromRgb(0xCC_0000u));
        properties.Scheme.ShouldBeNull();

        // The second run has no rPr. It follows one that has, so it is in the workbook's first font
        // and not in the cell's (§5); this workbook has no styles, so that font says nothing.
        text.Runs[1].Props.ShouldBe(Plain);
    }

    [Fact]
    public void A_scheme_replaces_the_typeface_and_a_theme_colour_resolves()
    {
        RichTextRunResult result = Read();
        RichText text = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextScheme)];

        RunProperties properties = text.Runs.ShouldHaveSingleItem().Props.ShouldNotBeNull();

        // §6.4: the scheme REPLACES the typeface. The run's own rFont is the falsifier — a reader
        // that merely defaulted the face when rFont was absent would pass without this.
        properties.FontName.ShouldBe(ParseFixtures.RichTextMinorLatin);
        properties.FontName.ShouldNotBe(ParseFixtures.RichTextOverriddenFont);
        properties.Scheme.ShouldBe(FontScheme.Minor);

        // @theme="4" → accent1, through §6.7.2's dk/lt swap table.
        properties.Color.ShouldBe(Rgba.FromRgb(Convert.ToUInt32(ParseFixtures.RichTextAccent1, 16)));
    }

    [Fact]
    public void Legacy_run_properties_are_one_W2009_and_one_approximated_occurrence()
    {
        RichTextRunResult result = Read();

        // §5: "reported once per workbook". Two entries mention the legacy properties and one of
        // them mentions four, so a per-run or per-string report would be five warnings, not one.
        ReportWarning warning = result.Warning(ParseWarnings.LegacyRunPropertiesIgnored);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Location.ShouldBeNull();

        FeatureEntry approximated = result.Feature(Features.F_PARSE_RichText, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(1);
        approximated.Detail.ShouldBe(RichTextReader.LegacyRunPropertiesIgnored);

        // The four legacy properties are parsed and ignored, so none of them reaches the model.
        RichText legacy = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextLegacyOn)];
        RunProperties properties = legacy.Runs.ShouldHaveSingleItem().Props.ShouldNotBeNull();
        properties.ShouldBe(Plain with { Bold = true });
    }

    [Fact]
    public void A_legacy_property_switched_off_is_neither_reported_nor_approximated()
    {
        RichTextRunResult result = Read();
        RichText text = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextLegacyOff)];

        // Nothing is being ignored, so the occurrence is faithful. Four of the five strings that
        // carry properties are `rendered` — this one, `runs`, `scheme` and `unknown-underline`.
        result.Feature(Features.F_PARSE_RichText, FeatureStatus.Rendered).Count.ShouldBe(4);
        text.Runs.ShouldHaveSingleItem().Props.ShouldBe(Plain with { Italic = true });
    }

    [Fact]
    public void An_unknown_underline_value_is_Single_and_one_W2010()
    {
        RichTextRunResult result = Read();
        RichText text = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextUnknownUnderline)];

        // §5, verbatim: "Unknown u/@val → Single + W2010".
        text.Runs.ShouldHaveSingleItem().Props.ShouldNotBeNull().Underline.ShouldBe(UnderlineKind.Single);

        ReportWarning warning = result.Warning(ParseWarnings.UnknownEnumValue);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldContain("wavy");
        warning.Message.ShouldContain("rPr/u/@val");

        // The entry that raised it is named, so an operator can find the string. §5's other
        // fifteen entries are all in the enumeration, which is why this is the only W2010.
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe(
            $"sst/si[{ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextUnknownUnderline) + 1}]");
    }

    [Fact]
    public void Phonetic_guide_text_is_never_folded_into_the_string()
    {
        RichTextRunResult result = Read();
        RichText text = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextPhonetic)];

        // The rPh holds a t of its own. A reader matching t by name at any depth would splice it in.
        RichRun run = text.Runs.ShouldHaveSingleItem();
        run.Text.ShouldBe("漢字");
        run.Text.ShouldNotContain("furigana");
    }

    [Fact]
    public void The_inline_string_decodes_through_the_same_reader()
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        byte[] container = File.ReadAllBytes(RepoPaths.FixtureInput(ParseFixtures.RichTextEscapes));
        ResolvedTheme? theme = ThemeRun.Build(container).Theme;

        RichText text = RichTextRun.ReadElement(
            container,
            "xl/worksheets/sheet1.xml",
            "is",
            theme,
            report);

        text.Runs.Select(run => run.Text).ShouldBe(ParseFixtures.RichTextInline.ExpectedRuns);

        RunProperties properties = text.Runs[0].Props.ShouldNotBeNull();
        properties.Bold.ShouldBe(true);

        // A bare <u/>: §5's "present without @val = single", and no warning for it.
        properties.Underline.ShouldBe(UnderlineKind.Single);
        properties.Color.ShouldBe(Rgba.FromRgb(0x00_00FFu));
        text.Runs[1].Props.ShouldBe(Plain);
    }

    [Fact]
    public void The_table_holds_shared_references()
    {
        RichTextRunResult result = Read();

        // §3: "cells ... share RichText references". Falsifiable: a table that re-parsed or copied
        // per access — a lazy IEnumerable, a projection — would hand out different objects here,
        // and a million cells naming one string would then cost a million strings.
        RichText[] first = [.. result.Strings];
        RichText[] second = [.. result.Strings];
        for (int index = 0; index < first.Length; index++)
        {
            first[index].ShouldBeSameAs(second[index]);
        }

        // Both spellings of an empty string are the one shared instance.
        result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextEmptyOpen)]
            .ShouldBeSameAs(RichText.Empty);
        result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextEmptyClosed)]
            .ShouldBeSameAs(RichText.Empty);
    }

    [Fact]
    public void The_table_is_recorded_and_the_run_ends_at_exit_1()
    {
        RichTextRunResult result = Read();

        result.Fault.ShouldBeNull();
        result.Feature(Features.F_PARSE_SharedStrings, FeatureStatus.Rendered)
            .Locations.ShouldHaveSingleItem()
            .ObjectId.ShouldBe("xl/sharedStrings.xml");

        // §7's ladder: one `approximated` occurrence and warnings present, nothing unsupported.
        result.Status.ShouldBe(ReportStatus.Warnings);
        result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Two_reads_of_the_fixture_produce_the_same_strings_and_the_same_report()
    {
        // FS-00 §3 R4 makes determinism a product feature, and §5's readers are the first in the
        // pipeline to build a table whose order comes out of a loop and a report whose feature
        // entries come out of a dictionary. Falsifiable: anything keyed on a hash order, any
        // static left over between reads, would show up as two different snapshots here.
        Snapshot().ShouldBe(Snapshot());
    }

    [Fact]
    public void The_whole_fixture_reads_identically_on_a_German_host()
    {
        // FS-01 §7: the ambient culture is not an input. Nothing either reader produces — the
        // decoded runs, the nine rPr members, the warning wordings, the feature entries, the exit
        // code — may move with it. The `runs` entry's sz="14.5" is the value that genuinely can,
        // so it is asserted to be IN the snapshot rather than merely equal across the two.
        string invariant = Snapshot();

        InGerman(Snapshot).ShouldBe(invariant);
        invariant.ShouldContain("|14.5|");
    }

    /// <summary>
    /// Everything one read of the fixture produces, flattened to one string: every run of every
    /// entry with its nine <c>rPr</c> members, every warning, every feature entry, the exit code.
    /// </summary>
    /// <returns>The snapshot.</returns>
    /// <remarks>
    /// Every number in it is written in the invariant culture on purpose. The point is to catch a
    /// culture that changed a parsed VALUE — 14.5 read as 145, or dropped altogether — not one
    /// that changed how this projection spells it, which would be the test's own bug.
    /// </remarks>
    private static string Snapshot()
    {
        RichTextRunResult result = Read();

        return string.Join(
            Separator,
            [
                .. result.Strings.Select(static (text, index) =>
                    Invariant(index) + ": " + string.Join(" + ", text.Runs.Select(Describe))),
                .. result.Warnings.Select(static warning => string.Join(
                    " ",
                    warning.Code,
                    warning.Severity.ToString(),
                    warning.Message,
                    "at",
                    warning.Location?.ObjectId)),
                .. result.Report.Features.Select(static entry => string.Join(
                    " ",
                    entry.Id,
                    entry.Status.ToString(),
                    "x" + Invariant(entry.Count),
                    entry.Detail)),
                "exit " + Invariant(result.ExitCode),
            ]);
    }

    /// <summary>One integer, spelled the way the invariant culture spells it.</summary>
    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One run as text: its characters, then its nine members or a dash for "inherit".</summary>
    private static string Describe(RichRun run) => run.Props is not RunProperties props
        ? $"[{run.Text}]-"
        : $"[{run.Text}]" + string.Join(
            "|",
            [
                props.FontName,
                props.SizePt?.ToString("R", CultureInfo.InvariantCulture),
                props.Bold?.ToString(),
                props.Italic?.ToString(),
                props.Underline?.ToString(),
                props.Strike?.ToString(),
                props.VertAlign?.ToString(),
                props.Color?.ToString(),
                props.Scheme?.ToString(),
            ]);

    /// <summary>
    /// Runs <paramref name="body"/> with <c>de-DE</c> current and restores the ambient culture.
    /// Same technique and same reasoning as <see cref="RichTextReaderTests"/>'s.
    /// </summary>
    private static T InGerman<T>(Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            // Self-check: without the ICU data this culture is the invariant one in disguise and
            // the comparison above would prove nothing.
            14.5.ToString("N1", CultureInfo.CurrentCulture).ShouldBe("14,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static RichTextRunResult Read() =>
        RichTextRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.RichTextEscapes));
}
