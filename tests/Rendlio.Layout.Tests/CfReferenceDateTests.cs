using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfReferenceDate"/> — FS-04 §5.7's first sentence: "<c>--reference-date YYYY-MM-DD</c>
/// if given; else in <c>--deterministic</c> mode 2000-01-01; else the conversion-time UTC date".
/// </summary>
/// <remarks>
/// A precedence, not three cases, so each branch is asserted against inputs that would satisfy a
/// <em>different</em> branch too — an implementation that tested deterministic mode first would pass
/// a test that only ever set one input at a time.
/// </remarks>
public sealed class CfReferenceDateTests
{
    private static readonly DateOnly Stated = new(2024, 1, 17);

    private static readonly DateOnly HostToday = new(2026, 8, 29);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stated_reference_date_wins_in_either_mode(bool deterministic)
    {
        // §5.7 puts `--reference-date` first, so it beats deterministic mode rather than losing to
        // it: a run that pinned a date has already said what it wants to be reproducible against,
        // and silently substituting 2000-01-01 for it would make the option a no-op in the one mode
        // it is most likely to be used in.
        CfReferenceDate.Resolve(Stated, deterministic, HostToday).ShouldBe(Stated);
    }

    [Fact]
    public void Deterministic_mode_with_no_stated_date_is_2000_01_01()
    {
        // The host date is supplied and must be ignored, which is the whole of what deterministic
        // mode buys here (FS-00 §3 R4): the same bytes render the same tomorrow.
        CfReferenceDate.Resolve(referenceDate: null, deterministic: true, HostToday)
            .ShouldBe(new DateOnly(2000, 1, 1));

        CfReferenceDate.DeterministicReferenceDate.ShouldBe(new DateOnly(2000, 1, 1));
    }

    [Fact]
    public void With_neither_option_the_hosts_UTC_date_is_used()
    {
        CfReferenceDate.Resolve(referenceDate: null, deterministic: false, HostToday).ShouldBe(HostToday);
    }

    [Fact]
    public void The_host_date_is_an_argument_and_never_a_clock_read()
    {
        // RENDLIO002 fails the build on DateTime.Now and FS-00 §3 R3 forbids the rest, so §5.7's
        // last branch can only be an injected value. Asserted as behaviour rather than left to the
        // analyzer: two different host dates give two different answers, which no implementation
        // that reached for a clock could produce.
        var early = new DateOnly(1999, 12, 31);

        CfReferenceDate.Resolve(null, deterministic: false, early).ShouldBe(early);
        CfReferenceDate.Resolve(null, deterministic: false, HostToday).ShouldBe(HostToday);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    public void The_reference_date_reaches_the_report_as_an_ISO_date_under_any_culture(string culture)
    {
        // W2503's {date} hole and FS-09 §3's detail both print this string, so the ambient culture
        // must not reach it: ar-SA would put the date on the Hijri calendar and th-TH on the
        // Buddhist one, either of which changes the report for identical input bytes (FS-00 §3 R4).
        var context = new CfEvaluationContext(Stated, DateSystem.Date1900);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            context.ReferenceDateText.ShouldBe("2024-01-17");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_single_digit_month_and_day_are_zero_padded()
    {
        // FS-10 spells the option `--reference-date YYYY-MM-DD`, so the text a report prints has to
        // be the same shape a user could feed back in.
        new CfEvaluationContext(new DateOnly(2000, 1, 1), DateSystem.Date1900)
            .ReferenceDateText.ShouldBe("2000-01-01");

        new CfEvaluationContext(new DateOnly(999, 12, 31), DateSystem.Date1904)
            .ReferenceDateText.ShouldBe("0999-12-31");
    }

    [Fact]
    public void The_context_carries_the_workbooks_own_date_system()
    {
        // Both members travel together because §5.7 needs both: R names a calendar date and the
        // date system says which calendar date a serial is. Reading the second wrong shifts every
        // serial in the file by 1 462 days (FS-01 §4.4).
        var context = new CfEvaluationContext(Stated, DateSystem.Date1904);

        context.ReferenceDate.ShouldBe(Stated);
        context.DateSystem.ShouldBe(DateSystem.Date1904);
    }
}
