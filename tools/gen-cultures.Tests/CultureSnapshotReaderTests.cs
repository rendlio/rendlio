using System.Globalization;
using Rendlio.Tools.GenCultures;

namespace GenCultures.Tests;

/// <summary>
/// What the reader takes out of .NET. These assert relationships, never absolute strings: the
/// values themselves are ICU's and vary by OS and ICU version, so pinning them here would be a
/// second, drifting copy of the snapshot — and would turn every OS update into a red suite. The
/// committed <c>CultureData.g.cs</c> is where absolute values are pinned
/// (<c>Rendlio.NumberFormats.Tests.CultureDataTests</c>).
/// </summary>
public sealed class CultureSnapshotReaderTests
{
    [Fact]
    public void Every_FS02_15_4_culture_reads_without_a_failure()
    {
        IReadOnlyList<CultureRow> rows = CultureSnapshotReader.ReadAll();

        rows.Count.ShouldBe(CultureTargets.All.Length);
        for (int index = 0; index < rows.Count; index++)
        {
            CultureRow row = rows[index];
            row.Bcp47.ShouldBe(CultureTargets.All[index].Bcp47);
            row.LocaleId.ShouldBe(CultureTargets.All[index].LocaleId);

            row.DecimalSep.ShouldNotBeNullOrEmpty(row.Bcp47);
            row.GroupSep.ShouldNotBeNullOrEmpty(row.Bcp47);
            row.GroupSizes.ShouldNotBeEmpty(row.Bcp47);
            row.MonthNames.Count.ShouldBe(12, row.Bcp47);
            row.MonthAbbr.Count.ShouldBe(12, row.Bcp47);
            row.DayNames.Count.ShouldBe(7, row.Bcp47);
            row.DayAbbr.Count.ShouldBe(7, row.Bcp47);
            row.AmDesignator.ShouldNotBeNull(row.Bcp47);
            row.PmDesignator.ShouldNotBeNull(row.Bcp47);
        }
    }

    [Fact]
    public void A_non_Gregorian_default_calendar_does_not_reach_the_snapshot()
    {
        // The one silent-corruption path this tool has. fa-IR defaults to the Persian calendar, so
        // without the forcing FS-02 §10.1 requires, month 1 would be فروردین while §10 indexes with
        // a Gregorian month number. Asserting inequality rather than the literal keeps the test
        // honest across ICU versions: whatever the names are, they must not be the default
        // calendar's.
        //
        // fa-IR is not a §15.4 culture, and does not need to be: the forcing is the same code path
        // for every culture, and no §15.4 culture still has a non-Gregorian default. ar-SA did
        // (UmAlQura) until newer ICU/CLDR data made Gregorian its default, which left this test
        // proving nothing. th-TH would not do either: the Thai Buddhist calendar changes only the
        // year, so its month names are the Gregorian ones and the inequality below could not hold.
        var persian = CultureInfo.GetCultureInfo("fa-IR");
        persian.DateTimeFormat.Calendar.ShouldNotBeOfType<GregorianCalendar>(
            "fa-IR's default calendar is Gregorian on this runtime, so this test proves nothing "
            + "any more — find another culture whose default calendar has its own month names, "
            + "or drop the test with the reason recorded.");

        CultureRow row = CultureSnapshotReader.Read(new CultureTarget(0x0429, "fa-IR"));

        row.MonthNames[0].ShouldNotBe(persian.DateTimeFormat.MonthNames[0]);
        row.MonthNames[0].ShouldBe(
            CultureSnapshotReader.GregorianDateNames(persian, "fa-IR").MonthNames[0]);
    }

    [Fact]
    public void Forcing_the_calendar_does_not_disturb_the_shared_culture_cache()
    {
        // GetCultureInfo hands back a process-wide cached instance. If the reader mutated it
        // instead of a clone, the first culture read would change what every later read — in the
        // tool and in the whole test host — sees.
        string before = CultureInfo.GetCultureInfo("fa-IR").DateTimeFormat.Calendar.GetType().Name;

        _ = CultureSnapshotReader.Read(new CultureTarget(0x0429, "fa-IR"));

        CultureInfo.GetCultureInfo("fa-IR").DateTimeFormat.Calendar.GetType().Name.ShouldBe(before);
    }

    [Fact]
    public void A_culture_this_runtime_does_not_know_fails_by_name()
    {
        // Not a silent skip: a row missing from the snapshot is a locale the engine would resolve
        // to en-US with no warning, which is the one outcome FS-02 §15 does not permit.
        Exception failure = Should.Throw<InvalidOperationException>(
            static () => CultureSnapshotReader.Read(new CultureTarget(0x0000, "not a culture")));

        failure.Message.ShouldContain("not a culture");
    }

    [Fact]
    public void Group_sizes_survive_as_a_list_rather_than_a_single_size()
    {
        // FS-02 §1 prints hi-IN's [3,2] as the reason the field is a list. A reader that took only
        // the first size would render lakh grouping as thousands with nothing to notice.
        int[] runtimeSizes = CultureInfo.GetCultureInfo("hi-IN").NumberFormat.NumberGroupSizes;
        runtimeSizes.Length.ShouldBeGreaterThan(
            1,
            "hi-IN has a single group size on this runtime's ICU, so this test no longer exercises "
            + "the multi-size path — pick another FS-02 §15.4 culture that does.");

        CultureRow row = CultureSnapshotReader.Read(new CultureTarget(0x0439, "hi-IN"));

        row.GroupSizes.ShouldBe(runtimeSizes);
    }
}
