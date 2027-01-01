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

/// The number a text spells with digits, a sign, a point and an exponent. What it has past 15 digits
/// is cut off. From 1E+308 on Excel takes none.
pub fn numeral(text: &str) -> Option<f64> {
    let text = text.trim_matches(' ');
    if !text.bytes().any(|b| b.is_ascii_digit()) {
        return None;
    }
    let n = text.parse::<f64>().ok().filter(|n| n.abs() < 1e308)?;
    if text.len() <= 15 {
        return Some(n);
    }
    let (mut kept, mut is_exponent) = (0, false);
    let cut = |c: char| {
        is_exponent |= c == 'e' || c == 'E';
        if is_exponent || !c.is_ascii_digit() || (kept == 0 && c == '0') {
            return c;
        }
        kept += 1;
        if kept > 15 {
            '0'
        } else {
            c
        }
    };
    text.chars().map(cut).collect::<String>().parse().ok()
}

/// `text` with ordinary digits, where it has digits of another script. Excel reads Arabic, Persian, Hindi,
/// Bengali and Thai ones, and none of full width.
fn with_plain_digits(text: &str) -> Option<String> {
    const ZEROS: [u32; 20] = [
        0x660, 0x6f0, 0x7c0, 0x966, 0x9e6, 0xa66, 0xae6, 0xb66, 0xbe6, 0xc66, 0xce6, 0xd66, 0xde6,
        0xe50, 0xed0, 0xf20, 0x1040, 0x1090, 0x17e0, 0x1810,
    ];
    if text.is_ascii() {
        return None;
    }
    let digit = |c: char| {
        let zero = ZEROS.iter().find(|zero| (**zero..**zero + 10).contains(&u32::from(c)))?;
        char::from_digit(u32::from(c) - zero, 10)
    };
    let is_other = text.chars().any(|c| digit(c).is_some());
    is_other.then(|| text.chars().map(|c| digit(c).unwrap_or(c)).collect())
}

pub fn read(text: &str, dates: DateSystem) -> Reading {
    let text = text.trim_matches(' ');
    if let Some(plain) = with_plain_digits(text) {
        return match read(&plain, dates) {
            Reading::No => Reading::No,
            _ => Reading::Unsure,
        };
    }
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
        // Thousands stand in threes, but the last group may be longer: `1,2345` is 12345.
        let whole = text.split('.').next().unwrap_or(text);
        let groups: Vec<&str> = whole.split(',').skip(1).collect();
        return groups.split_last().is_none_or(|(last, others)| {
            let last = last.trim_end_matches([' ', ')', '%', '$', '€']);
            last.len() >= 3 && others.iter().all(|g| g.len() == 3)
        });
    }
    // Digits in groups are a telephone number; with one group it is what stands around it.
    let amount = text.trim_matches(['-', '+', '(', ')', '$', '€', '%', ' ']);
    digits.len() <= 2 && !amount.contains(' ')
}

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

fn is_month(word: &str) -> bool {
    MONTHS.iter().any(|m| is_named(word, m))
}

/// Whether `word` is the month or its first three letters.
fn is_named(word: &str, month: &str) -> bool {
    word == month || (word.len() == 3 && month.starts_with(word))
}

/// Whether a text that [`read`] is unsure of can be the number `n` under any setting.
pub fn could_be(text: &str, n: f64) -> bool {
    if let Some(plain) = with_plain_digits(text) {
        return could_be(&plain, n);
    }
    let (shape, numbers) = spelled(text);
    let has_time = shape.contains(':')
        || shape.ends_with(['a', 'p'])
        || shape.contains("am")
        || shape.contains("pm");
    let has_day = shape.contains(['m', '/']) && !(shape.ends_with("am") || shape.ends_with("pm"))
        || shape.trim_start_matches(['-', '+', '(', '$', ' ']).contains('-');
    if let ("d d/d", [whole, part, of]) = (shape.as_str(), numbers.as_slice()) {
        let shown = f64::from(*whole) + f64::from(*part) / f64::from(*of);
        return (shown - n).abs() <= 1e-9;
    }
    if has_time && !has_day {
        // Hours can be many, though not more than four digits of them.
        return (0.0..417.0).contains(&n);
    }
    if has_day {
        // A year of four digits is one, and says which days it can be.
        let year = text.split(|c: char| !c.is_ascii_digit()).find(|d| d.len() == 4);
        let is_whole = has_time || (n - n.round()).abs() < 1e-6;
        return is_whole
            && match year.and_then(|y| y.parse::<f64>().ok()).map(|y| (y - 1900.0) * 365.25) {
                Some(first) => (first - 1500.0..first + 400.0).contains(&n),
                None => n > 0.5 && is_day(n, DateSystem::Excel1900),
            };
    }
    let digits: String = text.chars().filter(|c| c.is_ascii_digit() || *c == '.').collect();
    let Some(shown) = numeral(&digits) else {
        return true;
    };
    [shown, shown / 100.0].iter().any(|s| (s - n.abs()).abs() <= 1e-9 * s.abs())
}

/// Whether two texts, the first of which [`read`] is unsure of, show the same number to Excel. The same
/// text does, and one that is spelled the same way with other numbers does not. `None` for the rest.
pub fn could_be_same(a: &str, b: &str, dates: DateSystem) -> Option<bool> {
    if a.eq_ignore_ascii_case(b) {
        return Some(true);
    }
    let plain = [with_plain_digits(a), with_plain_digits(b)];
    if plain.iter().any(Option::is_some) {
        let [a, b] = [plain[0].as_deref().unwrap_or(a), plain[1].as_deref().unwrap_or(b)];
        return could_be_same(a, b, dates).filter(|is_same| !is_same);
    }
    let n = match read(b, dates) {
        Reading::No => return Some(false),
        Reading::Number(n) => return (!could_be(a, n)).then_some(false),
        Reading::Unsure => spelled(b),
    };
    let (shape, numbers) = spelled(a);
    // `1 1/2` is `1 2/4`, and `10:60` is `11:00`.
    let is_plain = !shape.contains(['.', ',']) && shape != "d d/d";
    let is_time = shape.contains(':') && numbers.iter().chain(&n.1).any(|n| *n > 59);
    (shape == n.0 && numbers != n.1 && is_plain && !is_time).then_some(false)
}

/// How a date is spelled, and its numbers: a month has the one it has in the year. `d` is a number of
/// one or two digits, `y` one of more.
fn spelled(text: &str) -> (String, Vec<u32>) {
    let (mut shape, mut numbers) = (String::new(), Vec::new());
    let lower = text.trim_matches(' ').to_ascii_lowercase();
    let mut rest = lower.as_str();
    while let Some(c) = rest.chars().next() {
        let is_word =
            |x: char| x.is_ascii_digit() == c.is_ascii_digit() && x.is_ascii_alphanumeric();
        let end = rest.find(|x| !is_word(x)).unwrap_or(rest.len()).max(c.len_utf8());
        let (word, after) = rest.split_at(end);
        match word.parse::<u32>() {
            Ok(n) => {
                shape.push(if word.len() > 2 { 'y' } else { 'd' });
                numbers.push(n);
            }
            Err(_) => match MONTHS.iter().position(|m| is_named(word, m)) {
                Some(month) => {
                    shape.push('m');
                    numbers.push(month as u32);
                }
                None => shape.push_str(word),
            },
        }
        rest = after;
    }
    (shape, numbers)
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
            ("0.30000000000000004", 0.3),
            ("100000000000000046385", 1e20),
            ("0.000123456789012345678", 0.000123456789012345),
            ("1.2345678901234567e2", 123.456789012345),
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
            "1,23,456",
            "12,34",
            "\u{661}\u{662} kg",
            "\u{ff11}\u{ff12}",
        ] {
            assert_eq!(read(text, DateSystem::Excel1900), Reading::No, "{text}");
        }
    }

    #[test]
    fn two_dates_spelled_alike_are_two_dates() {
        let same = |a, b| could_be_same(a, b, DateSystem::Excel1900);
        for (a, b, expected) in [
            ("1/2/2026", "1/2/2026", Some(true)),
            ("3 May", "3 may", Some(true)),
            ("1/2/2026", "1/3/2026", Some(false)),
            ("9/1/2026", "10/1/2026", Some(false)),
            ("3 May 2026", "3 June 2026", Some(false)),
            ("10:30", "10:31", Some(false)),
            ("1/2/2026", "soon", Some(false)),
            ("1/2/2026", "7.5", Some(false)),
            ("1/2/2026", "46024", None),
            ("1/2/2026", "01/02/2026", None),
            ("1/2/2026", "1/2/26", None),
            ("1/2/2026", "2 Jan 2026", None),
            ("3 Jan", "3 January", None),
            ("1 1/2", "1 2/4", None),
            ("10:60", "11:00", None),
            ("$5", "$5.00", None),
        ] {
            assert_eq!(same(a, b), expected, "{a} and {b}");
        }
        assert!(could_be("1/2/2026", 46054.0) && !could_be("1/2/2026", 100.0));
        assert!(could_be("3 May", 46145.0) && !could_be("3 May", 0.0) && !could_be("3 May", 0.5));
        assert!(could_be("10:30", 0.4375) && could_be("5 PM", 0.75) && !could_be("5 PM", 46145.0));
        assert!(could_be("1 1/2", 1.5) && !could_be("1 1/2", 2.0));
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
            "5 €",
            "12.50 €",
            "€ 5",
            "-5 €",
            "(5 €)",
            "1,234 €",
            "1,2345",
            "\u{661}\u{662}",
            "\u{967}\u{968}.\u{96b}",
        ] {
            assert_eq!(read(text, DateSystem::Excel1900), Reading::Unsure, "{text}");
        }
        assert!(could_be("$5", 5.0) && could_be("(5)", -5.0) && could_be("1,000", 1000.0));
        assert!(could_be("1/2/2026", 46024.0) && !could_be("1/2/2026", 1e7));
        assert!(!could_be("$5", 6.0));
        assert!(could_be("5 €", 5.0) && could_be("1,2345", 12345.0) && !could_be("5 €", 4.0));
        assert!(could_be("\u{661}\u{662}", 12.0) && !could_be("\u{661}\u{662}", 13.0));
        let same = |a, b| could_be_same(a, b, DateSystem::Excel1900);
        assert_eq!(same("\u{661}\u{662}", "12"), None);
        assert_eq!(same("\u{661}\u{662}", "\u{661}\u{663}"), Some(false));
    }
}
