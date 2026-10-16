using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The FS-16 §4 queue message: the six members, their names, their order and their values.
/// </summary>
/// <remarks>
/// This is a contract with a consumer written from the same FS text — the Lane B converter worker —
/// so a renamed member, a dropped one or an extra one is an FS-16 §4 change and an RFC, never a
/// silent drift. Asserted on the serialised bytes rather than on the object, because the bytes are
/// what the worker binds.
/// </remarks>
public sealed class ConvertJobMessageTests
{
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    [Fact]
    public void The_message_carries_the_six_members_FS_16_lists_in_the_order_it_lists_them()
    {
        using JsonDocument message = Serialise(ConversionOptions.Defaults, "2026-08-19T09:15:00Z");

        message.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["schemaVersion", "jobId", "mode", "inputBlob", "options", "enqueuedUtc"]);
    }

    [Fact]
    public void The_scalar_members_are_the_values_FS_16_gives()
    {
        using JsonDocument message = Serialise(ConversionOptions.Defaults, "2026-08-19T09:15:00Z");
        JsonElement root = message.RootElement;

        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("jobId").GetString().ShouldBe(JobIdentifier);
        root.GetProperty("mode").GetString().ShouldBe("convert");
        root.GetProperty("inputBlob").GetString().ShouldBe("uploads/" + JobIdentifier + "/in.xlsx");
        root.GetProperty("enqueuedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    [Theory]
    [InlineData(false, "convert")]
    [InlineData(true, "diagnose")]
    public void The_mode_is_the_pipeline_the_ladder_ran_spelled_as_FS_16_section_4_spells_it(
        bool diagnose,
        string expected)
    {
        // One queue and two modes, which is why §4 has a discriminator rather than two queues. The
        // strings are asserted as strings because the worker is a separate service binding this
        // JSON — a renamed value here is an FS-16 §4 change and an RFC, never a silent drift.
        //
        // A bool rather than the JobMode itself, because a `public` [Theory] method may not take an
        // `internal` parameter type (CS0051) and this assembly sees the service through
        // InternalsVisibleTo.
        using JsonDocument message = Serialise(
            ConversionOptions.Defaults,
            "2026-08-19T09:15:00Z",
            diagnose ? JobMode.Diagnose : JobMode.Convert);

        message.RootElement.GetProperty("mode").GetString().ShouldBe(expected);
    }

    [Fact]
    public void A_diagnose_message_differs_from_a_convert_one_in_the_mode_and_in_nothing_else()
    {
        // §3.4 changes one member of §4's message and no other. Asserted as an equality between the
        // two payloads with the discriminator taken out, so a member that started varying by mode —
        // a mode-dependent inputBlob, a dropped options object — fails here rather than at the
        // worker.
        const string Clock = "2026-08-19T09:15:00Z";

        string convert = Encoding.UTF8.GetString(
            ConvertJobMessage.For(JobIdentifier, JobMode.Convert, ConversionOptions.Defaults, Instant(Clock))
                .ToPayload()
                .ToArray());
        string diagnose = Encoding.UTF8.GetString(
            ConvertJobMessage.For(JobIdentifier, JobMode.Diagnose, ConversionOptions.Defaults, Instant(Clock))
                .ToPayload()
                .ToArray());

        convert.ShouldNotBe(diagnose);
        diagnose.Replace(
            "\"mode\":\"diagnose\"",
            "\"mode\":\"convert\"",
            StringComparison.Ordinal).ShouldBe(convert);
    }

    [Fact]
    public void A_mode_outside_the_two_throws_rather_than_being_written_as_convert()
    {
        // The failure direction is the point. A default-to-convert would enqueue a RENDERING job for
        // a request that asked only for a diagnosis, which is the one mistake §3.4's privacy rule
        // cannot survive; a producer that cannot spell the mode must not produce a message.
        Should.Throw<ArgumentOutOfRangeException>(
            () => ConvertJobMessage.For(
                JobIdentifier, (JobMode)42, ConversionOptions.Defaults, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void The_input_blob_names_the_container_and_the_path_the_upload_store_writes()
    {
        // The two halves are composed in two different files — this one and the blob adapter — so
        // the assertion is that they agree rather than that either spells it a certain way.
        using JsonDocument message = Serialise(ConversionOptions.Defaults, "2026-08-19T09:15:00Z");

        message.RootElement.GetProperty("inputBlob").GetString().ShouldBe(
            Rendlio.Playground.Api.Jobs.JobBlobs.UploadsContainer
            + "/"
            + Rendlio.Playground.Api.Jobs.JobBlobs.Upload(JobIdentifier));
    }

    [Fact]
    public void The_options_object_carries_its_four_members_in_FS_16_order()
    {
        using JsonDocument message = Serialise(ConversionOptions.Defaults, "2026-08-19T09:15:00Z");

        message.RootElement.GetProperty("options").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["pdfa", "email", "marketingOptIn", "corpusOptIn"]);
    }

    [Fact]
    public void An_absent_email_is_written_as_null_rather_than_omitted()
    {
        // Recorded as an FS-16 §4 [OPEN] on the type and in the lane README: §4's example shows the
        // member with a value and §3.1 types it `string?`, so emitting the key unconditionally makes
        // the options object a fixed four-member shape the consumer can bind without a branch.
        using JsonDocument message = Serialise(ConversionOptions.Defaults, "2026-08-19T09:15:00Z");

        message.RootElement.GetProperty("options").GetProperty("email").ValueKind
            .ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Every_option_the_caller_chose_reaches_the_message_unchanged()
    {
        ConversionOptions.TryParse(
            """{"pdfa":true,"email":"a@b.example","marketingOptIn":true,"corpusOptIn":true}""",
            out ConversionOptions options).ShouldBeTrue();

        using JsonDocument message = Serialise(options, "2026-08-19T09:15:00Z");
        JsonElement sent = message.RootElement.GetProperty("options");

        sent.GetProperty("pdfa").GetBoolean().ShouldBeTrue();
        sent.GetProperty("email").GetString().ShouldBe("a@b.example");
        sent.GetProperty("marketingOptIn").GetBoolean().ShouldBeTrue();
        sent.GetProperty("corpusOptIn").GetBoolean().ShouldBeTrue();
    }

    [Theory]
    [InlineData("2026-08-19T09:15:00Z", "2026-08-19T09:15:00Z")]
    [InlineData("2026-08-19T09:15:00.987654Z", "2026-08-19T09:15:00Z")]
    [InlineData("2026-08-19T11:15:00+02:00", "2026-08-19T09:15:00Z")]
    public void The_instant_is_utc_whole_seconds_and_z(string clock, string expected)
    {
        // §4 spells "2026-08-19T09:15:00Z". A non-UTC clock is converted rather than written as an
        // offset, and sub-second precision is truncated — a variable-length fractional part would
        // make the message's BYTES depend on the clock's resolution.
        using JsonDocument message = Serialise(ConversionOptions.Defaults, clock);

        message.RootElement.GetProperty("enqueuedUtc").GetString().ShouldBe(expected);
    }

    [Fact]
    public void The_same_job_serialises_to_the_same_bytes_twice()
    {
        // Determinism, which this lane still owes even though the engine's analyzers do not reach
        // here: a message whose bytes moved between two identical enqueues would make the queue
        // impossible to diff and a replay impossible to recognise.
        var message = ConvertJobMessage.For(
            JobIdentifier, JobMode.Convert, ConversionOptions.Defaults, Instant("2026-08-19T09:15:00Z"));

        message.ToPayload().ToArray().ShouldBe(message.ToPayload().ToArray());
    }

    [Fact]
    public void A_host_culture_with_other_separators_does_not_change_the_instant()
    {
        // `enqueuedUtc` is rendered with a custom format string, and `:` in one of those is resolved
        // through DateTimeFormatInfo.TimeSeparator — so a call site that lost its explicit
        // InvariantCulture would write `09!15!00` on a node whose locale said so, and the worker
        // (a different process, parsing §4's one spelling) would reject every message from it. The
        // sibling lane pins the same thing on the consuming side; this is the producing side.
        //
        // A mutated clone of the invariant culture rather than a named one: the repo sets
        // InvariantGlobalization, which for a test assembly makes PredefinedCulturesOnly true, so
        // `new CultureInfo("fi-FI")` throws rather than producing a Finnish culture. The clone needs
        // no ICU data and bites harder.
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            hostile.DateTimeFormat.TimeSeparator = "!";
            hostile.DateTimeFormat.DateSeparator = "!";
            CultureInfo.CurrentCulture = hostile;

            // The fixture bites: an unqualified render of the same instant is not the same text.
            Instant("2026-08-19T09:15:00Z").ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
                .ShouldBe("2026-08-19T09!15!00Z");

            using JsonDocument message = Serialise(ConversionOptions.Defaults, "2026-08-19T09:15:00Z");

            message.RootElement.GetProperty("enqueuedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void The_message_refuses_a_blank_job_or_a_null_options()
    {
        Should.Throw<ArgumentException>(
            () => ConvertJobMessage.For(
                " ", JobMode.Convert, ConversionOptions.Defaults, DateTimeOffset.UnixEpoch));
        Should.Throw<ArgumentNullException>(
            () => ConvertJobMessage.For(JobIdentifier, JobMode.Convert, null!, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Nothing_about_the_caller_beyond_the_options_is_in_the_message()
    {
        // §4 lists six members. The filename, the file, its size, its hash and the caller's address
        // are none of them, and the type has nowhere to put any of them — this is the assertion that
        // says so out loud for a reader of the JSON.
        ConversionOptions.TryParse("""{"email":"a@b.example"}""", out ConversionOptions options)
            .ShouldBeTrue();

        string json = Encoding.UTF8.GetString(
            ConvertJobMessage.For(JobIdentifier, JobMode.Convert, options, Instant("2026-08-19T09:15:00Z"))
                .ToPayload()
                .ToArray());

        json.ShouldNotContain("fileName", Case.Insensitive);
        json.ShouldNotContain("size", Case.Insensitive);
        json.ShouldNotContain("hash", Case.Insensitive);
        json.ShouldNotContain("ip", Case.Sensitive);
    }

    private static DateTimeOffset Instant(string iso8601) => DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static JsonDocument Serialise(
        ConversionOptions options,
        string clock,
        JobMode mode = JobMode.Convert) =>
        JsonDocument.Parse(
            ConvertJobMessage.For(JobIdentifier, mode, options, Instant(clock)).ToPayload().ToArray());
}
