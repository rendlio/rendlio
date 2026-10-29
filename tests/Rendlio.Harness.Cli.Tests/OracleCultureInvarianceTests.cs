using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The <c>oracle.json</c> sidecar and the resolved-palette digest under a hostile ambient culture —
/// the one input neither the rig nor the scorer gets to choose.
/// </summary>
/// <remarks>
/// <para><strong>A sidecar is written in one place and read in another.</strong> The rig writes it
/// (FS-13 §2.2 rule 3); <c>oracle-export</c> reads every one of them to decide what is still
/// outstanding, and §2.4 step 3 reads two whole trees oracle-vs-oracle. Those are different
/// processes, usually on different machines, and <see cref="CultureInfo.CurrentCulture"/> is the one
/// thing about them that is not pinned anywhere. A field whose text followed the ambient culture
/// would make a sidecar unreadable off the rig.</para>
/// <para><strong>And the failure is silent, which is why it is worth a suite.</strong>
/// <see cref="OracleBacklog"/> re-queues a sidecar it cannot parse rather than failing — the safe
/// reading, and the right one — so a leak here does not raise a diagnostic. It reports a
/// fully-exported corpus as a full backlog, and the rig re-exports everything, every run, forever.
/// Nothing in the exit ladder ever says so.</para>
/// <para><strong><c>exportedAtUtc</c> is not a hypothetical.</strong> Its format is
/// <c>yyyy-MM-ddTHH:mm:ssZ</c>, and in a custom date format string <c>:</c> is not a literal colon —
/// it is the placeholder for <see cref="DateTimeFormatInfo.TimeSeparator"/>, substituted on the way
/// out and matched on the way back in. The <c>-</c> and the <c>T</c> and the <c>Z</c> are literals;
/// the colons are the culture's. <see cref="OracleRecord"/> passes
/// <see cref="CultureInfo.InvariantCulture"/> at both ends, and these are the assertions that say so
/// out loud.</para>
/// <para><strong>A synthetic culture rather than a named one.</strong> A clone of the invariant
/// culture with its separators overridden needs no ICU data, so this reads identically on the two
/// operating systems this repo gates on — <c>docs/DEVELOPMENT.md</c> §6 checklist row 3 is the
/// class where a named culture's answer is whichever ICU build the runner happens to carry. It is
/// hostile by construction rather than by luck, and <see cref="InHostileCulture"/>'s self-check
/// fails loudly if it ever stops being so, rather than letting every assertion below pass vacuously.
/// The shape is <c>Rendlio.NumberFormats.Tests.HostileCultures</c>'.</para>
/// </remarks>
public sealed class OracleCultureInvarianceTests
{
    private const string Hash1 = "3f5a1e2b4c6d8f0a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f607182";
    private const string Hash2 = "aa11bb22cc33dd44ee55ff66007788990011223344556677889900aabbccddee";
    private const string FontHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string PaletteHash = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    [Fact]
    public void The_sidecar_timestamp_is_colon_separated_whatever_the_machine_separates_time_with()
    {
        string hostile = InHostileCulture(() =>
            OracleRecord.Timestamp(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero)));

        hostile.ShouldBe("2026-08-29T12:34:56Z");
    }

    [Fact]
    public void A_sidecar_is_the_same_bytes_whatever_culture_wrote_it()
    {
        // Byte-for-byte, not "parses to the same record": §2.4 step 3 diffs two trees, and a run
        // whose sidecars differed by a separator would report every file in the corpus as changed.
        string invariant = Sample().ToJson();

        InHostileCulture(() => Sample().ToJson()).ShouldBe(invariant);
    }

    [Fact]
    public void A_sidecar_from_the_rig_still_reads_on_a_machine_whose_culture_is_hostile()
    {
        // The asymmetric direction, and the one that matters: the rig writes, some other machine
        // reads. The text is produced OUTSIDE the hostile block on purpose — a sidecar written and
        // read under the same leak would agree with itself and assert nothing.
        string written = Sample().ToJson();

        OracleRecord read = InHostileCulture(() =>
        {
            OracleRecord.TryRead(written, out OracleRecord? parsed, out string? reason)
                .ShouldBeTrue(reason);
            return parsed!;
        });

        read.ShouldBe(Sample());
        read.ExportedAtUtc.ShouldBe(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero));
    }

    [Fact]
    public void A_sidecar_written_under_a_hostile_culture_reads_back_to_the_instant_it_recorded()
    {
        // And the other direction, which is the rig itself: a machine whose operator set a Swiss or
        // a Nordic locale is still a rig, and what it writes has to be readable by the scorer.
        string written = InHostileCulture(() => Sample().ToJson());

        OracleRecord.TryRead(written, out OracleRecord? read, out string? reason).ShouldBeTrue(reason);
        read!.ExportedAtUtc.ShouldBe(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero));
    }

    [Fact]
    public void An_exported_corpus_is_not_re_queued_by_a_machine_with_a_hostile_culture()
    {
        // The consequence of all of the above, end to end through the verb an operator runs. The
        // oracle is written under the ambient culture of THIS test host and the queue is computed
        // under the hostile one, which is exactly the rig-writes/scorer-reads split.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithOracle("PUB-0001");

        ToolRun run = InHostileCulture(() => repo.Export());

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("0 of 1 corpus entry has no oracle under 16.0.19029.20144-MEC.");
        run.Stdout.ShouldContain("Nothing to export.");
    }

    [Fact]
    public void The_resolved_palette_digest_does_not_move_with_the_ambient_culture()
    {
        // FS-13 §2.1's whole claim for this field is that it moves when the MACHINE changes. A
        // digest that also moved with the operator's locale would make every cross-check at
        // docs/ops/oracle-rig.md §7.2 step 4 a coin toss.
        string invariant = OracleHashes.ResolvedPalette(LightThemePalette());

        InHostileCulture(() => OracleHashes.ResolvedPalette(LightThemePalette())).ShouldBe(invariant);
    }

    /// <summary>FS-01 §6.7.2's 14 pinned constants, which are the Windows 11 light-theme palette.</summary>
    /// <returns>Every name of <see cref="OracleHashes.PalettePins"/> mapped to its sRGB.</returns>
    private static Dictionary<string, string> LightThemePalette() => new(StringComparer.Ordinal)
    {
        ["window"] = "FFFFFF",
        ["windowText"] = "000000",
        ["btnFace"] = "F0F0F0",
        ["btnShadow"] = "A0A0A0",
        ["highlight"] = "0078D4",
        ["grayText"] = "6D6D6D",
        ["infoBk"] = "FFFFE1",
        ["infoText"] = "000000",
        ["menuText"] = "000000",
        ["3dDkShadow"] = "696969",
        ["hotLight"] = "0066CC",
        ["captionText"] = "000000",
        ["menuHighlight"] = "0078D4",
        ["appWorkspace"] = "ABABAB",
    };

    private static OracleRecord Sample() => new(
        "PUB-0113",
        Hash1,
        "16.0.19029.20144",
        "MEC",
        new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero),
        "RIG-01",
        Hash2,
        FontHash,
        PaletteHash);

    /// <summary>
    /// Runs <paramref name="body"/> under a culture that separates time, dates and decimals
    /// differently from the invariant one, then restores the culture.
    /// </summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to the execution context, so a
    /// concurrently running test collection is unaffected.
    /// </remarks>
    private static T InHostileCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = HostileCulture();

            // Self-check. Without it a clone that stopped being a clone — or a test project that
            // lost the ability to set a culture at all — would make every assertion in this file
            // pass while testing nothing.
            new DateTime(2026, 8, 29, 12, 34, 56, DateTimeKind.Utc)
                .ToString("yyyy/MM/ddTHH:mm:ss", CultureInfo.CurrentCulture)
                .ShouldBe("2026!08!29T12.34.56");
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// A clone of the invariant culture whose time separator is <c>.</c>, whose date separator is
    /// <c>!</c> and whose decimal separator is <c>,</c>.
    /// </summary>
    /// <returns>The culture.</returns>
    /// <remarks>
    /// No real locale spells a date separator <c>!</c>, and that is the point: a separator that
    /// leaked into a sidecar shows up as something no reader could mistake for a plausible rendering
    /// of a date. A clone needs no ICU data, so this culture is the same one on Windows and on the
    /// Linux leg.
    /// </remarks>
    private static CultureInfo HostileCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.DateTimeFormat.TimeSeparator = ".";
        culture.DateTimeFormat.DateSeparator = "!";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        return culture;
    }
}
