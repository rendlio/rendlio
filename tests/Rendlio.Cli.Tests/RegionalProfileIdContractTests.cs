using System.Reflection;
using System.Text.Json;
using Rendlio.Engine;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §7.1's <c>regionalProfile</c> key held to the two things §7.1 states about it and nothing
/// else asserts: the id the FS publishes is the id a run echoes, and the digest that id carries is
/// taken over <b>every</b> field of the profile.
/// </summary>
/// <remarks>
/// <para><b>Why the published id needs an assertion of its own.</b>
/// <c>RegionalProfileCommandTests.The_echo_carries_the_profiles_name_and_a_digest_of_its_content</c>
/// asserts the id's <em>shape</em> — a name, an <c>@</c>, sixteen lowercase hex characters — and
/// that two profiles differing in <c>shortDate</c> get different ids. Neither notices a change to
/// the canonical form itself: rename a key in it, move the field set, change the encoder, and both
/// keep passing while every deterministic document's FS-07 §8.2 <c>/ID</c> moves under an unchanged
/// command line and §7.1's worked example quietly stops being true. The FS publishes one id for one
/// shipped preset, which is an oracle with a source — so it is read out of the document here rather
/// than transcribed into this file, and neither side can drift without the other.</para>
/// <para><b>Why the field sweep is over the record and not a list.</b> §7.1 says the canonical form
/// is "this same object form applied to its eighteen fields", and <c>CanonicalOptions</c> builds it
/// from a hand-written list of eighteen keys. A nineteenth field added to
/// <see cref="RegionalProfile"/> and forgotten there would make two machines differing only in that
/// field share an id — and through §8.2 share a document ID — which is the exact failure §7.1 gives
/// the digest for. Sweeping the record's own constructor covers the field nobody has written yet.</para>
/// </remarks>
public sealed class RegionalProfileIdContractTests : IDisposable
{
    /// <summary>A cell on every built-in id 0–49 — the workbook the sibling suite drives.</summary>
    private const string Fixture = "STY/numfmt-builtin-ids";

    /// <summary>The one shipped preset FS-10 §7.1 publishes the canonical id of.</summary>
    private const string PublishedPreset = "de-CH";

    /// <summary>Hex characters of SHA-256 the id keeps (FS-10 §7.1).</summary>
    private const int DigestLength = 16;

    /// <summary>
    /// One machine, deliberately synthetic and ASCII: the sweep below moves each field in turn, so
    /// what matters is that the values are distinct from their perturbations, not that they are any
    /// real locale's.
    /// </summary>
    private static readonly RegionalProfile Machine = new(
        Name: "sweep",
        Culture: "de-CH",
        Lcid: 2055,
        ShortDate: "dd.MM.yyyy",
        LongDate: "dddd, d. MMMM yyyy",
        ShortTime: "HH:mm",
        LongTime: "HH:mm:ss",
        DateSeparator: ".",
        TimeSeparator: ":",
        ListSeparator: ";",
        DecimalSeparator: ".",
        GroupSeparator: "'",
        CurrencySymbol: "CHF",
        CurrencyPositivePattern: 2,
        CurrencyNegativePattern: 2,
        Am: "AM",
        Pm: "PM",
        FirstDayOfWeek: 1);

    private readonly string _scratch;
    private readonly string _input;

    public RegionalProfileIdContractTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-profile-id-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);

        _input = Path.Combine(_scratch, "input.xlsx");
        File.Copy(CliTestPaths.FixtureInput(Fixture), _input);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    /// <summary>
    /// The id FS-10 §7.1 prints for the shipped <c>de-CH</c> preset is the id a run passing that
    /// preset echoes — read from the FS, measured through the binary.
    /// </summary>
    [Fact]
    public void The_id_section_7_1_publishes_is_the_id_a_run_echoes()
    {
        string published = PublishedId();

        var run = CliRun.Of(
            "sheets",
            "convert",
            _input,
            "-o",
            Path.Combine(_scratch, "out.pdf"),
            "--report",
            Path.Combine(_scratch, "report.json"),
            "--regional-profile",
            PublishedPreset);

        run.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode(), run.Diagnostics);

        using var report = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(_scratch, "report.json")));

        report.RootElement
            .GetProperty("options")
            .GetProperty("regionalProfile")
            .GetString()
            .ShouldBe(
                published,
                $"docs/FS/FS-10-cli.md §7.1 publishes '{published}' as the canonical id of the "
                    + $"shipped '{PublishedPreset}' preset. A run echoing anything else means the "
                    + "profile's canonical form moved — which also moves the FS-07 §8.2 document ID "
                    + "of every deterministic run that passes a profile. Re-measure both, or put "
                    + "the form back.");
    }

    /// <summary>
    /// Every field of a profile is inside the digest its id carries: moving any one of them, and
    /// nothing else, moves the digest.
    /// </summary>
    /// <remarks>
    /// The two facts asserted before the sweep are its control. Without them a sweep whose
    /// reflection found no fields, or whose rebuilt baseline was not the baseline, would be green
    /// for a reason that has nothing to do with the digest.
    /// </remarks>
    [Fact]
    public void Every_field_of_a_profile_moves_the_digest_its_id_carries()
    {
        ConstructorInfo constructor = Constructor();
        ParameterInfo[] fields = constructor.GetParameters();
        object?[] values = Values(fields);

        // Control 1: the sweep really walked the record, and not an empty list.
        fields.Select(static field => field.Name).ShouldContain("CurrencySymbol");

        // Control 2: the same values through the same route are the same profile and the same id,
        // so a difference below is the perturbation and not the rebuild.
        CanonicalOptions.IdOf(Profile(constructor, values))
            .ShouldBe(CanonicalOptions.IdOf(Machine));

        string pinned = Digest(CanonicalOptions.IdOf(Machine));

        for (int field = 0; field < fields.Length; field++)
        {
            object?[] moved = [.. values];
            moved[field] = Moved(fields[field], values[field]);

            Digest(CanonicalOptions.IdOf(Profile(constructor, moved)))
                .ShouldNotBe(
                    pinned,
                    $"'{fields[field].Name}' is a field of RegionalProfile that the canonical form "
                        + "FS-10 §7.1 digests does not carry, so two machines differing only in it "
                        + "echo one id and take one FS-07 §8.2 document ID. Add it to the form in "
                        + "CanonicalOptions.");
        }
    }

    /// <summary>
    /// The field count §7.1 states in prose is the record's own — the sentence the sweep above
    /// reads as its premise.
    /// </summary>
    /// <remarks>
    /// Two sources, neither restating the other: the FS's word and the constructor's shape. A field
    /// added to the record without the FS sentence moving reds here rather than leaving §7.1 saying
    /// something about the canonical form that is no longer true of it.
    /// </remarks>
    [Fact]
    public void The_field_count_section_7_1_states_is_the_records_own()
    {
        CliTestPaths.Fs10Section(7).ShouldContain("eighteen fields");

        Constructor().GetParameters().Length.ShouldBe(
            18,
            "FS-10 §7.1 calls the profile's canonical form 'this same object form applied to its "
                + "eighteen fields'. The record now has a different number of them, so either the "
                + "sentence or the record is stale.");
    }

    /// <summary>The <c>&lt;preset&gt;@&lt;digest&gt;</c> id FS-10 §7 publishes, read out of §7.</summary>
    private static string PublishedId()
    {
        string section = CliTestPaths.Fs10Section(7);
        string prefix = PublishedPreset + "@";
        List<string> published = [];

        for (int at = section.IndexOf(prefix, StringComparison.Ordinal);
            at >= 0;
            at = section.IndexOf(prefix, at + 1, StringComparison.Ordinal))
        {
            int digest = at + prefix.Length;

            if (digest + DigestLength > section.Length)
            {
                continue;
            }

            string candidate = section.Substring(digest, DigestLength);

            if (candidate.All(static character => char.IsAsciiHexDigitLower(character)))
            {
                published.Add(prefix + candidate);
            }
        }

        return published
            .Distinct(StringComparer.Ordinal)
            .ShouldHaveSingleItem(
                "FS-10 §7 states exactly one worked 'de-CH@<sixteen hex>' id, and this row is the "
                    + "assertion that it is the product's. Nothing to compare against means the "
                    + "example was dropped or renamed, not that the id is right.");
    }

    /// <summary>The record's primary constructor — its field list, in its own order.</summary>
    private static ConstructorInfo Constructor() =>
        typeof(RegionalProfile).GetConstructors().ShouldHaveSingleItem();

    /// <summary>
    /// <see cref="Machine"/>'s values, read back through the properties the constructor's
    /// parameters name.
    /// </summary>
    private static object?[] Values(ParameterInfo[] fields) =>
    [
        .. fields.Select(static field =>
            typeof(RegionalProfile).GetProperty(field.Name!)!.GetValue(Machine)),
    ];

    private static RegionalProfile Profile(ConstructorInfo constructor, object?[] values) =>
        (RegionalProfile)constructor.Invoke(values);

    /// <summary>The same field, moved — a different value of the same type.</summary>
    /// <exception cref="NotSupportedException">
    /// The record grew a field of a type this sweep cannot move, which is a decision for whoever
    /// added it rather than a field to skip.
    /// </exception>
    private static object Moved(ParameterInfo field, object? value) => value switch
    {
        string text => text + "-moved",
        int number => number + 1,
        _ => throw new NotSupportedException(
            $"RegionalProfile.{field.Name} is a {field.ParameterType.Name}, which this sweep has no "
                + "second value for. Give it one — a field it cannot move is a field it cannot "
                + "claim is inside the digest."),
    };

    /// <summary>The digest half of a canonical id.</summary>
    private static string Digest(string id) => id[(id.IndexOf('@', StringComparison.Ordinal) + 1)..];
}
