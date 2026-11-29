using System.Text.Json;
using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/NUM/regional-profile-de-ch/</c> and
/// <c>spec/fixtures/NUM/regional-profile-en-us-dash/</c>: the two shipped presets, composed
/// (FS-02 §16.4) and rendered.
/// </summary>
/// <remarks>
/// <para><b>Why this file is in the CLI's test project and not FS-02's.</b> The fixtures pin the
/// <b>shipped preset data</b> as much as the composition rule, and the presets are resolved by the
/// host — <see cref="RegionalProfiles"/> — because FS-00 §3 R4 keeps that resolution out of the
/// engine. A preset whose <c>shortDate</c> quietly changed would not move
/// <c>RegionalCompositionTests</c>, which builds its machines from the probe record; it moves this.
/// </para>
/// <para><b>Neither fixture carries a workbook, and that is deliberate.</b> The claim they make is
/// about a format code and a value, which is what an FS-02 <c>NUM/*</c> fixture is for; a new
/// <c>input.xlsx</c> would need an <c>spec/excel-verdicts.json</c> row, and a verdict needs the
/// FS-13 §2 rig, which is not commissioned. Inventing one would be worse than owning the gap. The
/// other half — that a profile really reaches the style read and the render — is pinned end to end
/// by <see cref="RegionalProfileCommandTests"/> against a workbook that already has a verdict.</para>
/// <para><b>And the expected strings are not a read-back of a run.</b> Every row was derived by
/// hand from FS-02 §16.4's table and §7's rendering rules before the code composed anything — a
/// generated golden would pin whatever the implementation did, which is the one thing a fixture
/// must not do. What they are <em>not</em> is an Excel reading: the composition rules are the
/// probe's (replayed by <c>RegionalCompositionTests</c>), but no Excel has been asked what a
/// <c>de-CH</c> box prints, and FS-02 <b>OPEN-27</b> is where that gap lives.</para>
/// </remarks>
public sealed class RegionalProfileFixtureTests
{
    /// <summary>One row of a fixture's <c>expected.json</c>.</summary>
    /// <param name="Id">The built-in <c>numFmtId</c>.</param>
    /// <param name="Value">The cell value, as a serial for the date and time ids.</param>
    /// <param name="Code">The code FS-02 §16.4 composes for it from the profile.</param>
    /// <param name="Text">What that code prints for <paramref name="Value"/>.</param>
    public sealed record Row(int Id, double Value, string Code, string Text);

    public static TheoryData<string> Fixtures() => new()
    {
        "NUM/regional-profile-de-ch",
        "NUM/regional-profile-en-us-dash",
    };

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_preset_composes_the_codes_the_fixture_states(string fixture)
    {
        (RegionalProfile profile, Row[] rows, _) = Load(fixture);
        IReadOnlyDictionary<int, string> composed = BuiltInFormatCodes.Compose(profile).Codes;

        // Read before anything is compared against it: an empty row set would make every
        // assertion below vacuous and the fixture would pass by describing nothing.
        rows.Length.ShouldBe(10);

        foreach (Row row in rows)
        {
            composed[row.Id].ShouldBe(row.Code, $"{fixture} id {row.Id}");
        }

        // Exactly the ten §16.4 answers, and no eleventh: a composition that grew a key would
        // otherwise pass every row above while pinning an id nothing measured.
        composed.Keys.Order().ShouldBe(rows.Select(static row => row.Id).Order());
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_composed_codes_print_what_the_fixture_states(string fixture)
    {
        (RegionalProfile profile, Row[] rows, _) = Load(fixture);
        IReadOnlyDictionary<int, string> composed = BuiltInFormatCodes.Compose(profile).Codes;

        // The profile's own culture, because FS-10 §2 makes a profile imply one — so a row whose
        // group separator is the culture's and whose currency symbol is the profile's is rendered
        // the way the command line that named only the profile would render it.
        EngineCultures.TryGet(profile.Culture, out CultureSpec? culture).ShouldBeTrue(profile.Culture);

        var engine = new NumberFormatEngine();

        foreach (Row row in rows)
        {
            CompiledFormat compiled = engine.Compile(
                composed[row.Id],
                culture!,
                date1904: false,
                IndexedPalette.Default.LegacyValues);

            string printed = string.Concat(
                engine.Format(NumberFormats.CellValue.ForNumber(row.Value), compiled)
                    .Segments
                    .OfType<OutText>()
                    .Select(static segment => segment.Text));

            printed.ShouldBe(row.Text, $"{fixture} id {row.Id} ({composed[row.Id]})");
        }
    }

    /// <summary>
    /// The three ids a profile cannot answer stay on FS-02 §16's pin, whichever preset is named.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_ids_section_16_4_cannot_answer_keep_the_pin(string fixture)
    {
        (RegionalProfile profile, _, int[] pinned) = Load(fixture);
        RegionalComposition composition = BuiltInFormatCodes.Compose(profile);

        pinned.ShouldBe([15, 16, 17]);

        foreach (int id in pinned)
        {
            EffectiveNumberFormat resolved = BuiltInFormatCodes.Resolve(null, id, composition);
            resolved.Code.ShouldBe(BuiltInFormatCodes.Pinned[id]);
            resolved.ComposedFrom.ShouldBeNull();
            resolved.MachineComposed.ShouldBeTrue();
        }
    }

    private static (RegionalProfile Profile, Row[] Rows, int[] Pinned) Load(string fixture)
    {
        using var document = JsonDocument.Parse(
            File.ReadAllBytes(CliTestPaths.FixtureFile(fixture, "expected.json")));

        JsonElement root = document.RootElement;
        string name = root.GetProperty("profile").GetString()!;

        RegionalProfiles.Presets.TryGetValue(name, out RegionalProfile? profile)
            .ShouldBeTrue($"{fixture} names a profile no preset carries: {name}");

        // The fixture states the culture it expects the preset to imply, so a preset that changed
        // culture would redden here rather than quietly rendering through a different one.
        profile!.Culture.ShouldBe(root.GetProperty("culture").GetString());

        Row[] rows =
        [
            .. root.GetProperty("rows").EnumerateArray().Select(static row => new Row(
                row.GetProperty("id").GetInt32(),
                row.GetProperty("value").GetDouble(),
                row.GetProperty("code").GetString()!,
                row.GetProperty("text").GetString()!)),
        ];

        int[] pinned = [.. root.GetProperty("pinned").EnumerateArray().Select(static id => id.GetInt32())];

        return (profile, rows, pinned);
    }
}
