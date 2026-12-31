namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §4.4's serial mapping, asserted against the FS pseudocode rather than against the
/// implementation: every expected value below is derived from §4.4's branches and from the
/// proleptic Gregorian calendar, never from an observed Excel output.
/// </summary>
/// <remarks>
/// This contract is consumed by FS-02 §10.1 and §4.4 declares it normative, so the assertions are
/// deliberately exhaustive at the boundaries: both epochs, both anomalies of the 1900 system, the
/// upper bound of each system and the first value past it, and the round-trip asymmetry §4.4
/// creates on purpose (serial 60 has no pre-image).
/// </remarks>
public sealed class DateSerialTests
{
    [Theory]

    // §4.4's four 1900 branches, in the order the pseudocode tests them.
    [InlineData(0, 1900, 1, 0)]            // "day zero" — a day number no calendar has
    [InlineData(1, 1900, 1, 1)]            // 1899-12-31 + 1
    [InlineData(59, 1900, 2, 28)]          // the last day before the fictitious leap day
    [InlineData(60, 1900, 2, 29)]          // the fictitious 1900 leap day
    [InlineData(61, 1900, 3, 1)]           // 1899-12-30 + 61 — real Gregorian from here on
    [InlineData(36_526, 2000, 1, 1)]       // a mid-range control
    [InlineData(46_086, 2026, 3, 5)]       // the offset probe the two date fixtures share
    [InlineData(2_958_465, 9999, 12, 31)]  // §4.4's upper bound
    public void The_1900_system_maps_a_serial_the_way_section_4_4_says(int serial, int year, int month, int day)
    {
        DateSerial.SerialToDateParts(serial, DateSystem.Date1900)
            .ShouldBe(new DateParts(year, month, day, 0));
    }

    [Theory]

    // 1904 has neither anomaly: serial 0 is an ordinary date and the run through February is the
    // real calendar's — 1904 is a leap year, so 59 lands on a 29 February that existed.
    [InlineData(0, 1904, 1, 1)]
    [InlineData(59, 1904, 2, 29)]
    [InlineData(60, 1904, 3, 1)]
    [InlineData(61, 1904, 3, 2)]
    [InlineData(44_624, 2026, 3, 5)]
    [InlineData(2_957_003, 9999, 12, 31)]
    public void The_1904_system_maps_a_serial_the_way_section_4_4_says(int serial, int year, int month, int day)
    {
        DateSerial.SerialToDateParts(serial, DateSystem.Date1904)
            .ShouldBe(new DateParts(year, month, day, 0));
    }

    [Fact]
    public void The_day_fraction_is_delivered_raw()
    {
        // §4.4: "FS-01 delivers (y, m, d, frac); FS-02 owns hour/minute/second derivation and all
        // display rounding." So a quarter of a day is 0.25 here and not 06:00.
        DateSerial.SerialToDateParts(46_086.25, DateSystem.Date1900)
            .ShouldBe(new DateParts(2026, 3, 5, 0.25));

        // Day zero carries one too — the branch returns `frac`, not zero.
        DateSerial.SerialToDateParts(0.5, DateSystem.Date1900)
            .ShouldBe(new DateParts(1900, 1, 0, 0.5));

        // And so does the fictitious leap day.
        DateSerial.SerialToDateParts(60.75, DateSystem.Date1900)
            .ShouldBe(new DateParts(1900, 2, 29, 0.75));
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(-1)]
    [InlineData(-1_000_000)]
    public void A_negative_serial_is_invalid_in_both_systems(double serial)
    {
        // §4.4: "if S < 0: return InvalidDate", stated before the systems diverge. The 1904
        // system's negative elapsed-time display is FS-01 OPEN-10; until that discovery lands the
        // documented fallback applies to both.
        DateSerial.SerialToDateParts(serial, DateSystem.Date1900).ShouldBeNull();
        DateSerial.SerialToDateParts(serial, DateSystem.Date1904).ShouldBeNull();
    }

    [Theory]

    // One past each system's own bound. The two differ by exactly the epoch offset, which is what
    // makes them two constants rather than one.
    [InlineData(2_958_466, DateSystem.Date1900)]
    [InlineData(2_957_004, DateSystem.Date1904)]
    public void A_serial_past_9999_12_31_is_invalid(double serial, DateSystem system)
    {
        DateSerial.SerialToDateParts(serial, system).ShouldBeNull();
    }

    [Fact]
    public void The_two_bounds_are_one_epoch_offset_apart()
    {
        // 2 958 465 − 2 957 003 = 1 462, the same offset every date in a re-saved workbook shifts
        // by. Asserted as an identity so the three constants cannot drift apart.
        (DateSerial.MaxDays1900 - DateSerial.MaxDays1904).ShouldBe(DateSerial.EpochOffsetDays);
        DateSerial.EpochOffsetDays.ShouldBe(1462);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_non_finite_serial_is_invalid(double serial)
    {
        // Not a rule about Excel — FS-01 §4.3's numeric row refuses a `v` that does not round-trip
        // as a finite number, so no workbook can carry one. This is the public function refusing
        // to answer a question that has no answer, rather than flooring NaN to a day count.
        DateSerial.SerialToDateParts(serial, DateSystem.Date1900).ShouldBeNull();
        DateSerial.SerialToDateParts(serial, DateSystem.Date1904).ShouldBeNull();
    }

    [Theory]

    // §4.4's inverse for the 1900 system: the split at 1900-03-01 and the run before it.
    [InlineData(1900, 1, 1, 1)]
    [InlineData(1900, 2, 28, 59)]
    [InlineData(1900, 3, 1, 61)]
    [InlineData(2026, 3, 5, 46_086)]
    [InlineData(9999, 12, 31, 2_958_465)]
    public void The_1900_inverse_maps_a_date_the_way_section_4_4_says(int year, int month, int day, double serial)
    {
        DateSerial.SerialFrom(new DateTime(year, month, day), DateSystem.Date1900).ShouldBe(serial);
    }

    [Theory]
    [InlineData(1904, 1, 1, 0)]
    [InlineData(1904, 2, 29, 59)]
    [InlineData(2026, 3, 5, 44_624)]
    [InlineData(9999, 12, 31, 2_957_003)]
    public void The_1904_inverse_maps_a_date_the_way_section_4_4_says(int year, int month, int day, double serial)
    {
        DateSerial.SerialFrom(new DateTime(year, month, day), DateSystem.Date1904).ShouldBe(serial);
    }

    [Fact]
    public void The_inverse_never_produces_serial_60()
    {
        // §4.4: "serial 60 is never produced." The day before the fictitious leap day maps to 59
        // and the day after it to 61, so nothing in between has a pre-image — walking the whole
        // 1900 run makes that a property rather than two spot checks.
        var serials = new List<double>();
        for (var date = new DateTime(1900, 1, 1); date <= new DateTime(1900, 12, 31); date = date.AddDays(1))
        {
            serials.Add(DateSerial.SerialFrom(date, DateSystem.Date1900).ShouldNotBeNull());
        }

        serials.ShouldNotContain(60);
        serials.Take(59).ShouldBe(Enumerable.Range(1, 59).Select(static day => (double)day));
        serials.Skip(59).First().ShouldBe(61);
    }

    /// <summary>
    /// §4.4's strict 1900 system: 0 is 30 December 1899, there is a day 60, and both directions agree
    /// with the common system from 61 on.
    /// </summary>
    [Theory]
    [InlineData(0, 1899, 12, 30)]
    [InlineData(1, 1899, 12, 31)]
    [InlineData(2, 1900, 1, 1)]
    [InlineData(60, 1900, 2, 28)]
    [InlineData(61, 1900, 3, 1)]
    [InlineData(46_387, 2026, 12, 31)]
    [InlineData(2_958_465, 9999, 12, 31)]
    public void The_strict_1900_system_counts_straight_on(int serial, int year, int month, int day)
    {
        DateSerial.SerialToDateParts(serial, DateSystem.Strict1900).ShouldBe(new DateParts(year, month, day, 0));
        DateSerial.SerialFrom(new DateTime(year, month, day), DateSystem.Strict1900).ShouldBe(serial);
    }

    [Fact]
    public void A_strict_workbook_has_the_ends_of_a_common_one()
    {
        DateSerial.SerialToDateParts(0, DateSystem.Strict1904).ShouldBe(new DateParts(1904, 1, 1, 0));
        foreach (DateSystem system in (DateSystem[])[DateSystem.Strict1900, DateSystem.Strict1904])
        {
            DateSerial.SerialToDateParts(-0.5, system).ShouldBeNull();
            DateSerial.SerialToDateParts(2_958_466, system).ShouldBeNull();
            DateSerial.SerialFrom(new DateTime(1899, 12, 29), system).ShouldBeNull();
        }
    }

    [Fact]
    public void A_date_before_the_epoch_has_no_serial()
    {
        // FS-01 §4.3's "date before the system epoch … kept as Text + W1022" needs the inverse to
        // say so rather than to return a negative number.
        DateSerial.SerialFrom(new DateTime(1899, 12, 31), DateSystem.Date1900).ShouldBeNull();
        DateSerial.SerialFrom(new DateTime(1899, 12, 30), DateSystem.Date1900).ShouldBeNull();
        DateSerial.SerialFrom(new DateTime(1903, 12, 31), DateSystem.Date1904).ShouldBeNull();

        // 1900-01-01 is the first date the 1900 system has, and 1904-01-01 the first the other
        // one has — the boundary on the accepting side.
        DateSerial.SerialFrom(new DateTime(1900, 1, 1), DateSystem.Date1900).ShouldBe(1);
        DateSerial.SerialFrom(new DateTime(1904, 1, 1), DateSystem.Date1904).ShouldBe(0);
    }

    [Fact]
    public void The_inverse_carries_the_time_of_day_as_seconds_over_86400()
    {
        DateSerial.SerialFrom(new DateTime(2026, 3, 5, 6, 0, 0), DateSystem.Date1900).ShouldBe(46_086.25);
        DateSerial.SerialFrom(new DateTime(2026, 3, 5, 18, 0, 0), DateSystem.Date1900).ShouldBe(46_086.75);
        DateSerial.SerialFrom(new DateTime(2026, 3, 5, 6, 0, 0), DateSystem.Date1904).ShouldBe(44_624.25);
    }

    [Theory]
    [InlineData(1904, 1, 1)]
    [InlineData(1950, 6, 15)]
    [InlineData(2026, 3, 5)]
    [InlineData(9999, 12, 31)]
    public void The_same_date_is_1462_serials_apart_between_the_systems(int year, int month, int day)
    {
        // The one property that catches an epoch read the wrong way round, stated as an identity
        // over dates both systems can express rather than as two hard-coded numbers.
        var date = new DateTime(year, month, day);
        double under1900 = DateSerial.SerialFrom(date, DateSystem.Date1900).ShouldNotBeNull();
        double under1904 = DateSerial.SerialFrom(date, DateSystem.Date1904).ShouldNotBeNull();

        (under1900 - under1904).ShouldBe(DateSerial.EpochOffsetDays);
    }

    [Theory]
    [InlineData(61, DateSystem.Date1900)]
    [InlineData(46_086, DateSystem.Date1900)]
    [InlineData(2_958_465, DateSystem.Date1900)]
    [InlineData(0, DateSystem.Date1904)]
    [InlineData(44_624, DateSystem.Date1904)]
    [InlineData(2_957_003, DateSystem.Date1904)]
    public void A_serial_outside_the_anomalies_round_trips(double serial, DateSystem system)
    {
        // Everything except the 1900 system's two anomalies is a bijection, which is the property
        // FS-02 §10.1 leans on when it formats a stored serial as a date.
        DateParts parts = DateSerial.SerialToDateParts(serial, system).ShouldNotBeNull();

        DateSerial.SerialFrom(new DateTime(parts.Year, parts.Month, parts.Day), system).ShouldBe(serial);
    }
}
