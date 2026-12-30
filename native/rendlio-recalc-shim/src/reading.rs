//! What Excel makes of a text where it wants a number.
//!
//! A cell that holds the text `5` counts as 5 in `$A1+0`, and so do `5%` and `2026-01-15`. Excel
//! reads far more than that, by the regional settings of the computer it runs on: `1,000`, `$5`,
//! `15 Jan`, `5 PM`. Those are [`Reading::Unsure`] here, and a rule that needs one is refused by
//! name. What no setting makes a number, `Room 5` or `v1.2`, is `#VALUE!` in Excel and here.
//!
//! Measured in Excel 16.0.20625 with English (United States) settings on 2026-12-29.

use formualizer_common::DateSystem;

#[derive(Debug, PartialEq)]
pub enum Reading {
    Number(f64),
    No,
    /// A number under some regional setting, or an amount or a date that only Excel reads.
    Unsure,
}

/// The serial of the last day Excel has, 31 December 9999, in the 1900 system.
const LAST_DAY: f64 = 2_958_465.0;

/// How many days the 1904 system is behind the 1900 one.
const DAYS_1904: f64 = 1_462.0;

/// Whether `day` is one that Excel has.
pub fn is_day(day: f64, dates: DateSystem) -> bool {
    let last = match dates {
        DateSystem::Excel1900 => LAST_DAY,
        DateSystem::Excel1904 => LAST_DAY - DAYS_1904,
    };
    (0.0..last + 1.0).contains(&day)
}

/// The number a text spells with digits, a sign, a point and an exponent.
pub fn numeral(text: &str) -> Option<f64> {
    let text = text.trim_matches(' ');
    if !text.bytes().any(|b| b.is_ascii_digit()) {
        return None;
    }
    text.parse::<f64>().ok().filter(|n| n.is_finite())
}

pub fn read(text: &str, dates: DateSystem) -> Reading {
    let text = text.trim_matches(' ');
    if !text.bytes().any(|b| b.is_ascii_digit()) {
        return Reading::No;
    }
    let share = || text.strip_suffix('%').filter(|t| !t.ends_with(' ')).and_then(numeral);
    if let Some(n) = numeral(text).or_else(|| share().map(|n| n / 100.0)) {
        return Reading::Number(n);
    }
    if let Some(day) = iso_day(text) {
        return Reading::Number(match dates {
            DateSystem::Excel1900 => day,
            DateSystem::Excel1904 => day - DAYS_1904,
        });
    }
    if may_be_a_number(text) {
        Reading::Unsure
    } else {
        Reading::No
    }
}

/// The 1900 serial of `yyyy-mm-dd`, from March 1900 on: before that the two calendars differ.
fn iso_day(text: &str) -> Option<f64> {
    let mut parts = text.split('-').map(|p| {
        let is_number = (1..=4).contains(&p.len()) && p.bytes().all(|b| b.is_ascii_digit());
        is_number.then(|| p.parse::<i64>().ok()).flatten()
    });
    let (Some(Some(y)), Some(Some(m)), Some(Some(d)), None) =
        (parts.next(), parts.next(), parts.next(), parts.next())
    else {
        return None;
    };
    let is_leap = y % 4 == 0 && (y % 100 != 0 || y % 400 == 0);
    let days = match m {
        2 => 28 + i64::from(is_leap),
        4 | 6 | 9 | 11 => 30,
        1..=12 => 31,
        _ => return None,
    };
    if !(1901..=9999).contains(&y) || !(1..=days).contains(&d) {
        return None;
    }
    // Days from the civil calendar, March being the first month of its year.
    let (y, m) = if m <= 2 { (y - 1, m + 9) } else { (y, m - 3) };
    let era_days = 365 * y + y / 4 - y / 100 + y / 400 + (153 * m + 2) / 5 + d;
    // 1 January 1901 is day 367.
    const BEFORE: i64 =
        365 * 1900 + 1900 / 4 - 1900 / 100 + 1900 / 400 + (153 * 10 + 2) / 5 + 1 - 367;
    Some((era_days - BEFORE) as f64)
}

/// Whether some setting of Excel could read a number, a date, a time or an amount in `text`, which
/// holds a digit.
fn may_be_a_number(text: &str) -> bool {
    let mut has_month = false;
    let mut has_hour = false;
    for word in text.split(|c: char| !c.is_alphabetic()).filter(|w| !w.is_empty()) {
        match word.to_ascii_lowercase().as_str() {
            "am" | "pm" => has_hour = true,
            "a" | "p" if text.ends_with(word) && text.contains(' ') => has_hour = true,
            "e" => {}
            word if is_month(word) => has_month = true,
            _ => return false,
        }
    }
    let is_sign = |c: char| {
        c.is_alphabetic() || c.is_ascii_digit() || " .,-/:$€£¥()%+'\u{a0}\u{202f}".contains(c)
    };
    if !text.chars().all(is_sign) || text.matches('.').count() > 1 {
        return false;
    }
    let digits: Vec<&str> =
        text.split(|c: char| !c.is_ascii_digit()).filter(|d| !d.is_empty()).collect();
    let inside = text.trim_start_matches(['-', '+', '(', '$', ' ']);
    if has_month || inside.contains(['-', '/']) {
        // A day, a month and a year, with a time perhaps, or a fraction.
        return digits.iter().all(|d| d.len() <= 2 || d.len() == 4);
    }
    if has_hour || text.contains(':') {
        return true;
    }
    if text.contains(',') {
        // Thousands stand in threes.
        let whole = text.split('.').next().unwrap_or(text);
        let after = whole.split(',').skip(1);
        return after.map(|g| g.trim_end_matches([' ', ')', '%'])).all(|g| g.len() == 3);
    }
    // Digits in groups are a telephone number; with one group it is what stands around it.
    digits.len() <= 2 && !text.trim_matches(['-', '+', '(', ')', '$', '%', ' ']).contains(' ')
}

fn is_month(word: &str) -> bool {
    const MONTHS: [&str; 12] = [
        "january",
        "february",
        "march",
        "april",
        "may",
        "june",
        "july",
        "august",
        "september",
        "october",
        "november",
        "december",
    ];
    MONTHS.iter().any(|m| *m == word || (word.len() == 3 && m.starts_with(word)))
}

/// Whether a text that [`read`] is unsure of can be the number `n` under any setting.
pub fn could_be(text: &str, n: f64) -> bool {
    let has_day = text.contains(['/', ':']) || text.chars().any(char::is_alphabetic) || {
        text.trim_start_matches(['-', '+', '(', '$', ' ']).contains('-')
    };
    if has_day {
        return is_day(n, DateSystem::Excel1900);
    }
    let digits: String = text.chars().filter(|c| c.is_ascii_digit() || *c == '.').collect();
    let Some(shown) = numeral(&digits) else {
        return true;
    };
    [shown, shown / 100.0].iter().any(|s| (s - n.abs()).abs() <= 1e-9 * s.abs())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_text_is_the_number_excel_reads_in_it() {
        for (text, expected) in [
            ("5", 5.0),
            (" 5 ", 5.0),
            ("-1.5", -1.5),
            ("1e2", 100.0),
            ("007", 7.0),
            ("5%", 0.05),
            ("2026-01-15", 46037.0),
            ("2026-1-5", 46027.0),
            ("1901-01-01", 367.0),
            ("2024-02-29", 45351.0),
            ("9999-12-31", 2_958_465.0),
        ] {
            assert_eq!(read(text, DateSystem::Excel1900), Reading::Number(expected), "{text}");
        }
        assert_eq!(read("2026-01-15", DateSystem::Excel1904), Reading::Number(44575.0));
    }

    #[test]
    fn what_is_no_number_anywhere_is_none() {
        for text in [
            "",
            " ",
            "abc",
            "Room 5",
            "Q3 2026",
            "v1.2",
            "10.5.3",
            "1,5",
            "12-345",
            "555-1234",
            "5 kg",
            "+49 170 1234567",
            "100-200",
            "ID-7",
            "2026-01-15T10:00",
            "A-12",
            "#5",
            "TRUE",
            "inf",
            "NaN",
            "1 2",
            "May",
        ] {
            assert_eq!(read(text, DateSystem::Excel1900), Reading::No, "{text}");
        }
    }

    #[test]
    fn what_a_setting_decides_is_left_open() {
        for text in [
            "1,000",
            "$5",
            "(5)",
            "15 Jan 2026",
            "1/2/2026",
            "10:30",
            "5 PM",
            "3 May",
            "Jan 2026",
            "10-12",
            "1/2",
            "1 1/2",
            "€5",
            "1,234.56",
            "2026-02-30",
            "2026-01",
            "May 5, 2026",
        ] {
            assert_eq!(read(text, DateSystem::Excel1900), Reading::Unsure, "{text}");
        }
        assert!(could_be("$5", 5.0) && could_be("(5)", -5.0) && could_be("1,000", 1000.0));
        assert!(could_be("1/2/2026", 46024.0) && !could_be("1/2/2026", 1e7));
        assert!(!could_be("$5", 6.0));
    }
}
