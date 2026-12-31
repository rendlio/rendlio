namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §10: a serial through a <see cref="SectionKind.Date"/> or <see cref="SectionKind.Elapsed"/>
/// section.
/// </summary>
internal static class DateRenderer
{
    // The years a Buddhist year is ahead of ours (§10.7).
    private const int BuddhistYears = 543;

    /// <summary>Renders a serial through a date or elapsed section.</summary>
    /// <param name="value">The cell's value.</param>
    /// <param name="minus">Whether §6 puts a minus before the section.</param>
    /// <param name="section">The section.</param>
    /// <param name="date1904">The workbook's date system.</param>
    /// <param name="strict">Whether the workbook is a strict one (§10.1 rule 8).</param>
    /// <returns>The display, its class, and any per-occurrence diagnostic.</returns>
    internal static FormatResult Render(double value, bool minus, FormatSection section, bool date1904, bool strict)
    {
        bool count = IsBareCount(section.Tokens);
        if (value < 0 && (!date1904 || strict) && !count)
        {
            // §10.1 rules 1 and 8: the 1900 system has no negative date or time, whichever section the
            // code gives it, and a strict workbook has none in either system. A bare count such as `[h]`
            // is a number and is shown.
            return HashFill(value, section, negative: true);
        }

        int subSecondDigits = 0;
        foreach (FormatToken token in section.Tokens)
        {
            if (token is DateToken { Field: DateField.SubSecond } field)
            {
                subSecondDigits = Math.Max(subSecondDigits, field.Length);
            }
        }

        DateCalendar? calendar = count ? null : section.Calendar;
        if (!DateSerial.TryRead(Math.Abs(value), subSecondDigits, date1904, strict, calendar, out DateParts parts))
        {
            return HashFill(value, section, negative: false);
        }

        var writer = new OutSegmentWriter(section.Numerals);
        if (minus)
        {
            writer.Append('-');
        }

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case DateToken field:
                    Append(writer, field, parts, section, subSecondDigits);
                    break;

                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case FillToken fill:
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                case PercentToken:
                    writer.Append('%');
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {section.Kind} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 and the compiler's own rejections leave it only date "
                        + "fields, literals, fills, skips and a percent.");
            }
        }

        return new FormatResult(
            writer.Complete(),
            section.Color,
            ValueClass.Date,
            NumericHashEligible: true,
            Diagnostics: []);
    }

    /// <summary>
    /// Whether the section shows elapsed counts and nothing else of the date or the time. Such a count
    /// needs no calendar: Excel prints it for a negative and past the year 9999.
    /// </summary>
    private static bool IsBareCount(FormatToken[] tokens) => Array.TrueForAll(
        tokens,
        static token => token is not DateToken
        {
            Field: not (DateField.ElapsedHour or DateField.ElapsedMinute or DateField.ElapsedSecond),
        });

    /// <summary>One field (§4's token table, §10.1, §10.4–§10.6).</summary>
    private static void Append(
        OutSegmentWriter writer,
        DateToken token,
        DateParts parts,
        FormatSection section,
        int subSecondDigits)
    {
        CultureSpec culture = section.Culture;
        int hour = parts.SecondOfDay / 3600;
        switch (token.Field)
        {
            case DateField.Year when token.Length == 0:
                // The name of an era, which no calendar but Japan's prints (§4).
                break;

            case DateField.Year:
                AppendYear(writer, parts.Year, token.Length);
                break;

            case DateField.ThaiYear:
                AppendYear(writer, parts.Year + BuddhistYears, token.Length);
                break;

            case DateField.BuddhistYear or DateField.CalendarYear when token.Length == 2:
                writer.AppendShortBuddhistYear(parts.Year + (token.Field == DateField.BuddhistYear ? BuddhistYears : 0));
                break;

            case DateField.BuddhistYear:
                AppendYear(writer, parts.Year + BuddhistYears, token.Length);
                break;

            case DateField.CalendarYear:
                AppendYear(writer, parts.Year, token.Length);
                break;

            case DateField.EraName:
                writer.Append(JapaneseEra.Of(parts).Written(token.Length));
                break;

            case DateField.EraYearOrFirst when JapaneseEra.Of(parts).YearOf(parts) == 1:
                writer.Append(JapaneseEra.FirstYearSign);
                break;

            case DateField.EraYear or DateField.EraYearOrFirst:
                writer.AppendField(JapaneseEra.Of(parts).YearOf(parts), token.Length);
                break;

            case DateField.MonthNum:
                writer.AppendField(parts.Month, token.Length);
                break;

            case DateField.MonthAbbr:
                writer.Append(culture.MonthAbbr[parts.Month - 1]);
                break;

            case DateField.MonthFull:
                writer.Append(culture.MonthNames[parts.Month - 1]);
                break;

            case DateField.MonthInitial:
                writer.Append(Initial(culture.MonthNames[parts.Month - 1]));
                break;

            case DateField.DayNum:
                writer.AppendField(parts.Day, token.Length);
                break;

            case DateField.DayAbbr:
                writer.Append(culture.DayAbbr[parts.Weekday]);
                break;

            case DateField.DayFull:
                writer.Append(culture.DayNames[parts.Weekday]);
                break;

            case DateField.Hour:
                // §10.4: with a designator in the section, 1–12.
                writer.AppendField(section.TwelveHour ? ((hour + 11) % 12) + 1 : hour, token.Length);
                break;

            case DateField.Minute:
                writer.AppendField(parts.SecondOfDay / 60 % 60, token.Length);
                break;

            case DateField.Second:
                writer.AppendField(parts.SecondOfDay % 60, token.Length);
                break;

            case DateField.SubSecond:
                // The section is rounded at its finest field, and a shorter one beside it is cut.
                writer.Append(culture.DecimalSep);
                writer.AppendValue(OutSegmentWriter.Padded(parts.SubSecond, subSecondDigits)[..token.Length]);
                break;

            case DateField.AmPm:
                writer.Append(hour < 12 ? culture.AmDesignator : culture.PmDesignator);
                break;

            case DateField.ApShort when section.NamesLocale:
                writer.Append(hour < 12 ? culture.AmDesignator : culture.PmDesignator);
                break;

            case DateField.ApShort:
                writer.Append((char)(hour < 12 ? token.Length & 0xFF : token.Length >> 8));
                break;

            case DateField.ElapsedHour:
                writer.AppendElapsed(parts.ElapsedSeconds / 3600, token.Length);
                break;

            case DateField.ElapsedMinute:
                writer.AppendElapsed(parts.ElapsedSeconds / 60, token.Length);
                break;

            case DateField.ElapsedSecond:
                writer.AppendElapsed(parts.ElapsedSeconds, token.Length);
                break;

            default:
                throw new InvalidOperationException($"FS-02 §10 has no rendering for {token.Field}.");
        }
    }

    /// <summary>The first character of a month's name (§4's <c>mmmmm</c>), a surrogate pair whole.</summary>
    private static string Initial(string name) =>
        name.Length == 0 ? string.Empty
        : name[..(name.Length > 1 && char.IsSurrogatePair(name[0], name[1]) ? 2 : 1)];

    /// <summary>
    /// A year. One of four digits is written digit by digit also by numerals that count; one of two is a field.
    /// </summary>
    private static void AppendYear(OutSegmentWriter writer, int year, int length)
    {
        if (length == 2)
        {
            writer.AppendField(year % 100, length);
        }
        else
        {
            writer.AppendValue(OutSegmentWriter.Padded(year, length));
        }
    }

    /// <summary>§10.1 rules 1 and 6: a value the date system does not have fills the cell with <c>#</c>.</summary>
    private static FormatResult HashFill(double value, FormatSection section, bool negative) =>
        new(
            [new OutFill('#')],
            section.Color,
            ValueClass.Date,
            NumericHashEligible: true,
            [
                negative
                    ? new FormatDiagnostic(
                        DiagnosticKind.NegativeDateUnder1900,
                        NumberFormatWarnings.NegativeDateUnder1900,
                        Status: null,
                        MessageArgs: [])
                    : new FormatDiagnostic(
                        DiagnosticKind.DateSerialOutOfRange,
                        NumberFormatWarnings.DateSerialOutOfRange,
                        Status: null,
                        [value]),
            ]);
}
