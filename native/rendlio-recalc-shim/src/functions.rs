//! Functions that formulas in cells use and rules do not, where the engine's answer is not Excel's.
//!
//! The line is that of ADR-019 decision 4: a function the engine has, and only where its answer was
//! measured to differ, or where it would have to look into cells that it does not hold. Everything
//! else is the engine's. Read off Excel 16.0.20625 on 2026-12-30, each function over some hundred
//! arguments of every kind (`spec/fixtures/REC/calculated-cells`).
//!
//! An argument comes here as [`crate::corrections`] left it: a number is a number, a text a text, and an
//! error has been answered already ([`first_error`]).

use std::collections::HashMap;

use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};

use crate::corrections::{error, first_digits, number_of, to_number, unanswered, write_number};
use crate::given::Given;
use crate::intersect::{kind, Kind};
use crate::reading::is_day;

/// The seconds of a day.
const DAY: f64 = 86_400.0;

/// From 2^27 on Excel has no sine.
const LAST_ANGLE: f64 = 134_217_728.0;

/// The longest text a formula can make, in units of UTF-16.
const LONGEST: usize = 32_767;

/// The error that is the answer because it is among the arguments, or `None`.
///
/// Excel hands on the first error it comes across, and which that is depends on the function. Where two
/// kinds are there, nobody has said it, and the answer is left open.
pub fn first_error(name: &str, given: &[Given]) -> Option<LiteralValue> {
    let is_read = |at: usize| match name {
        "IFERROR" | "IFNA" | "ISERROR" | "ISERR" | "ISNA" | "ISBLANK" | "ISTEXT" | "ISNONTEXT"
        | "ISNUMBER" | "ISLOGICAL" | "ISREF" | "COUNT" | "COUNTA" | "COUNTBLANK" | "ROW"
        | "COLUMN" | "ROWS" | "COLUMNS" | "ERROR.TYPE" | "TYPE" | "COUNTIF" | "COUNTIFS"
        | "SUMIF" | "SUMIFS" | "AVERAGEIF" | "AVERAGEIFS" | "MAXIFS" | "MINIFS" | "SUBTOTAL"
        | "AGGREGATE" | "VLOOKUP" | "HLOOKUP" | "SUMPRODUCT" => false,
        // Errors among the cells that are looked through are passed over.
        "MATCH" | "LOOKUP" | "XLOOKUP" | "XMATCH" | "INDEX" => false,
        "RANK" | "RANK.EQ" | "RANK.AVG" => at != 1,
        _ => true,
    };
    let mut found: Option<LiteralValue> = None;
    let mut look = |v: &LiteralValue| match (&found, v) {
        (Some(LiteralValue::Error(first)), LiteralValue::Error(e)) => first.kind == e.kind,
        (None, LiteralValue::Error(_)) => {
            found = Some(v.clone());
            true
        }
        _ => true,
    };
    for (_, one) in given.iter().enumerate().filter(|(at, _)| is_read(*at)) {
        let is_clear = match one {
            Given::Omitted => true,
            Given::One(v) => look(v),
            Given::List(list) => list.values.iter().all(&mut look),
            Given::Cells(cells) => cells.filled().all(|(_, _, v)| look(v)),
        };
        if !is_clear {
            return Some(unanswered("one of two errors"));
        }
    }
    let is_before = |one: &Given| number_of(&one.first()).is_some_and(|n| n < 0.0);
    if name == "YEARFRAC" && found.is_some() && given.iter().any(is_before) {
        return Some(unanswered("one of two errors"));
    }
    found
}

/// Whether argument `at` of `name` is cells, and an error that stands there instead the answer: `#REF!` for a
/// column that is no more, `#NAME?` for a name that never was. An error in one of the cells is not.
pub fn reads_cells(name: &str, at: usize) -> bool {
    let is_asked = matches!(
        name,
        "COUNTBLANK"
            | "COUNTIF"
            | "COUNTIFS"
            | "SUMIF"
            | "SUMIFS"
            | "AVERAGEIF"
            | "AVERAGEIFS"
            | "MAXIFS"
            | "MINIFS"
            | "SUBTOTAL"
            | "AGGREGATE"
            | "RANK"
            | "RANK.EQ"
            | "RANK.AVG"
            | "VLOOKUP"
            | "HLOOKUP"
            | "LOOKUP"
            | "INDEX"
            | "ROW"
            | "COLUMN"
            | "ROWS"
            | "COLUMNS"
    );
    is_asked && matches!(kind(name, at), Kind::Range | Kind::Whole)
}

/// What `name` makes of an error that it is given in the place of cells, or `None` where it is given none.
///
/// What is looked for, the rank and the number of a total come before it with an error of their own, and no
/// criterion does, wherever it stands (16.0.20625, 2027-01-02).
pub fn without_cells(name: &str, given: &[Given], dates: DateSystem) -> Option<LiteralValue> {
    let mut errors = given.iter().enumerate().filter_map(|(at, one)| match one {
        Given::One(LiteralValue::Error(e)) if reads_cells(name, at) => Some(e),
        _ => None,
    });
    let error = errors.next()?;
    if errors.any(|other| other.kind != error.kind) {
        return Some(unanswered("one of two errors"));
    }
    let (before, is_number) = match name {
        "SUBTOTAL" | "RANK" | "RANK.EQ" | "RANK.AVG" => (1, true),
        "AGGREGATE" => (2, true),
        "VLOOKUP" | "HLOOKUP" | "LOOKUP" => (1, false),
        _ => (0, false),
    };
    for one in &given[..before] {
        let value = match one.value() {
            value if is_number => to_number(&value, dates, false),
            value => value,
        };
        if let LiteralValue::Error(_) = value {
            return Some(value);
        }
    }
    Some(LiteralValue::Error(error.clone()))
}

/// Whether nobody has looked what `name` makes of `given`: which cell of several it reads, or a single
/// value among those of a range.
pub fn is_unknown_of(name: &str, given: &Given) -> bool {
    match name {
        "N" | "T" | "ISEVEN" | "ISODD" => given.is_several(),
        "MODE" | "MODE.SNGL" => matches!(given, Given::One(_)),
        _ => false,
    }
}

/// Leaves it open which of two kinds of errors is the answer.
pub fn is_torn(given: &[Given]) -> bool {
    first_error("", given).is_some_and(|e| match e {
        LiteralValue::Error(e) => e.kind == ExcelErrorKind::Value,
        _ => false,
    }) && crate::corrections::has_unanswered()
}

/// What `name` makes of `given`, or `None` where that is the engine's to say.
pub fn answer(name: &str, given: &[Given], dates: DateSystem) -> Option<LiteralValue> {
    let one = |at: usize| given.get(at).map(Given::first);
    let number = |at: usize| match given.get(at) {
        None | Some(Given::Omitted) => None,
        Some(given) => match given.first() {
            LiteralValue::Boolean(b) => Some(f64::from(u8::from(b))),
            LiteralValue::Empty => Some(0.0),
            other => number_of(&other),
        },
    };
    let of = |kind| Some(error(kind));
    let is = |n: f64| {
        Some(if n.is_finite() { LiteralValue::Number(n) } else { error(ExcelErrorKind::Num) })
    };
    use ExcelErrorKind::{Div, Num, Value};
    match name {
        "SIN" | "COS" | "TAN" if number(0)?.abs() >= LAST_ANGLE => of(Num),
        "SIN" => is(turned(number(0)?).0),
        "COS" => is(turned(number(0)?).1),
        "TAN" => is(turned(number(0)?).0 / turned(number(0)?).1),
        "ROWS" | "COLUMNS" => match one(0)? {
            e @ LiteralValue::Error(_) if matches!(given[0], Given::One(_)) => Some(e),
            _ => None,
        },
        // The engine multiplies the two lengths, and what does not fit into 64 bits comes out small.
        "REPT" if number(1)? >= 32_768.0 && one(0)? != LiteralValue::Text(String::new()) => {
            of(Value)
        }
        "SUBSTITUTE" if given.len() > 3 && number(3)? < 1.0 => of(Value),
        "CEILING.MATH" | "FLOOR.MATH" => {
            let (n, step) = (number(0)?, number(1).unwrap_or(1.0).abs());
            if step == 0.0 {
                return is(0.0);
            }
            // The third argument turns the way of a number below 0 round.
            let is_turned = n < 0.0 && number(2).unwrap_or(0.0) != 0.0;
            let steps = first_digits(n / step);
            let is_up = (name == "CEILING.MATH") != is_turned;
            is(step * if is_up { steps.ceil() } else { steps.floor() })
        }
        "LOG" if given.len() > 1 && number(0)? > 0.0 && number(1)? == 1.0 => of(Div),
        // Without a base it is the logarithm to 10, and with 10 as the base a quotient.
        "LOG" if given.len() == 1 && number(0)? > 0.0 => is(number(0)?.log10()),
        "RADIANS" => is(number(0)? * (std::f64::consts::PI / 180.0)),
        "DEGREES" => is(number(0)? * (180.0 / std::f64::consts::PI)),
        "ACOS" if number(0)?.abs() <= 1.0 => is(std::f64::consts::FRAC_PI_2 - number(0)?.asin()),
        "COSH" => is((number(0)?.exp() + (-number(0)?).exp()) / 2.0),
        "CEILING" | "FLOOR" => {
            let (n, step) = (number(0)?, number(1)?);
            if n == 0.0 {
                return is(0.0);
            }
            if step == 0.0 {
                return if name == "FLOOR" { of(Div) } else { is(0.0) };
            }
            if n > 0.0 && step < 0.0 {
                return of(Num);
            }
            // A number that is a multiple over fifteen digits is one.
            let steps = first_digits(n / step);
            is(step * if name == "CEILING" { steps.ceil() } else { steps.floor() })
        }
        "TIME" => {
            const MOST: f64 = i16::MAX as f64;
            let parts = [number(0)?, number(1)?, number(2)?].map(f64::trunc);
            if parts.iter().any(|n| *n > MOST) {
                return of(Num);
            }
            let seconds = parts[0] * 3_600.0 + parts[1] * 60.0 + parts[2];
            if seconds < 0.0 {
                return of(Num);
            }
            is((seconds / DAY).fract())
        }
        "HOUR" | "MINUTE" | "SECOND" => {
            let time = number(0)?;
            if !is_day(time, dates) {
                return of(Num);
            }
            let seconds = (time.fract() * DAY).round() % DAY;
            is(match name {
                "HOUR" => (seconds / 3_600.0).floor(),
                "MINUTE" => (seconds / 60.0).floor() % 60.0,
                _ => seconds % 60.0,
            })
        }
        "DAYS" => {
            let (to, from) = (number(0)?.floor(), number(1)?.floor());
            if !is_day(to, dates) || !is_day(from, dates) {
                return of(Num);
            }
            is(to - from)
        }
        "HYPERLINK" if given.len() > 1 => Some(crate::corrections::filled(&one(1)?)),
        "HYPERLINK" => Some(as_text(units(&one(0)?)?)),
        "MODE" | "MODE.SNGL" => {
            let all = all_numbers(given)?;
            let mut times = HashMap::new();
            for n in &all {
                *times.entry(n.to_bits()).or_insert(0) += 1;
            }
            let times = |n: f64| times[&n.to_bits()];
            // The first of those that are there most often, and at least twice.
            let most = all.iter().map(|n| times(*n)).max().unwrap_or(0);
            match all.iter().find(|n| most > 1 && times(**n) == most) {
                Some(n) => is(*n),
                None => of(ExcelErrorKind::Na),
            }
        }
        "STDEV" | "STDEV.S" | "VAR" | "VAR.S" | "STDEVP" | "STDEV.P" | "VARP" | "VAR.P" => {
            let all = all_numbers(given)?;
            let count = all.len() as f64;
            let is_all = name.contains('P');
            if count < if is_all { 1.0 } else { 2.0 } {
                return of(Div);
            }
            let sum = all.iter().sum::<f64>();
            let squares = all.iter().map(|n| n * n).sum::<f64>();
            // From the squares, unless that would lose more than two digits.
            let spread = if squares - sum * sum / count < squares * 0.01 {
                let middle = sum / count;
                let spread = all.iter().map(|n| (n - middle) * (n - middle)).sum::<f64>();
                spread / if is_all { count } else { count - 1.0 }
            } else if is_all {
                (count * squares - sum * sum) / (count * count)
            } else {
                (squares - sum * sum / count) / (count - 1.0)
            };
            is(if name.starts_with("STDEV") { spread.sqrt() } else { spread })
        }
        "PERCENTILE" | "PERCENTILE.INC" => is_or(percentile(numbers(given.first()?)?, number(1)?)),
        "QUARTILE" | "QUARTILE.INC" => {
            is_or(percentile(numbers(given.first()?)?, number(1)?.trunc() / 4.0))
        }
        "FIXED" if number(1).unwrap_or(2.0) > 9.0 => {
            Some(unanswered("a number written with more than nine decimals"))
        }
        // Excel's own sum for the half: 2.025 is no multiple and a half of 0.05 to it.
        "MROUND" => {
            let (value, step) = (number(0)?, number(1)?);
            if value * step <= 0.0 {
                return None;
            }
            is((value / step + 0.5 + 2.5e-15).floor() * step)
        }
        "DATEDIF" | "DAYS360" | "YEARFRAC" => {
            let (from, to) = (number(0)?.floor(), number(1)?.floor());
            if !is_day(from, dates) || !is_day(to, dates) {
                return of(Num);
            }
            let is_early = |n: f64| dates == DateSystem::Excel1900 && n <= 60.0;
            if is_early(from) || is_early(to) {
                return Some(unanswered("a time between dates of early 1900"));
            }
            match name {
                "DATEDIF" => {
                    let is_of_year =
                        matches!(one(2)?, LiteralValue::Text(t) if t.eq_ignore_ascii_case("yd"));
                    let (first, last) = (civil(from, dates), civil(to, dates));
                    if !is_of_year || from > to {
                        return None;
                    }
                    if (first.1, first.2) == (2, 29) {
                        return Some(unanswered("the days after a 29 February without its year"));
                    }
                    is(days_of_year(first, last))
                }
                "DAYS360" => {
                    let is_european = number(2).unwrap_or(0.0) != 0.0;
                    is(days_360(civil(from, dates), civil(to, dates), is_european, false))
                }
                _ => {
                    let (from, to) = (from.min(to), from.max(to));
                    // With the calendar from 1904 on it counts both days one later than they are.
                    let later = f64::from(u8::from(dates == DateSystem::Excel1904));
                    let thirties = |is_european| {
                        let [from, to] = [from, to].map(|day| civil(day + later, dates));
                        days_360(from, to, is_european, true) / 360.0
                    };
                    is(match number(2).unwrap_or(0.0).trunc() {
                        0.0 => thirties(false),
                        2.0 => (to - from) / 360.0,
                        3.0 => (to - from) / 365.0,
                        4.0 => thirties(true),
                        _ => return Some(unanswered("a part of a year of its own length")),
                    })
                }
            }
        }
        "ROMAN" => {
            const SIGNS: [(u32, &str); 13] = [
                (1000, "M"),
                (900, "CM"),
                (500, "D"),
                (400, "CD"),
                (100, "C"),
                (90, "XC"),
                (50, "L"),
                (40, "XL"),
                (10, "X"),
                (9, "IX"),
                (5, "V"),
                (4, "IV"),
                (1, "I"),
            ];
            let n = number(0)?.trunc();
            if !(0.0..4_000.0).contains(&n) {
                return of(Value);
            }
            if given.len() > 1 && number(1) != Some(0.0) {
                return Some(unanswered("a shorter kind of Roman number"));
            }
            let (mut left, mut said) = (n as u32, String::new());
            for (worth, sign) in SIGNS {
                while left >= worth {
                    left -= worth;
                    said.push_str(sign);
                }
            }
            Some(LiteralValue::Text(said))
        }
        "GCD" => {
            const MOST: f64 = 9_007_199_254_740_992.0;
            let mut all = Vec::new();
            for one in given {
                let held: Vec<LiteralValue> = match one {
                    Given::Cells(cells) => cells.filled().map(|(_, _, v)| v.clone()).collect(),
                    Given::List(list) => list.values.clone(),
                    one => vec![one.first()],
                };
                for v in held {
                    match number_of(&v) {
                        Some(n) => all.push(n.trunc()),
                        None if v == LiteralValue::Empty => {}
                        None => return of(Value),
                    }
                }
            }
            if all.is_empty() {
                return of(Value);
            }
            if all.iter().any(|n| !(0.0..MOST).contains(n)) {
                return of(Num);
            }
            is(all.into_iter().fold(0.0, |a, b| {
                let (mut a, mut b) = (a, b);
                while b != 0.0 {
                    (a, b) = (b, a % b);
                }
                a
            }))
        }
        "NPV" => {
            let rate = number(0)?;
            if rate == -1.0 {
                return of(Div);
            }
            let (mut total, mut period) = (0.0, 0);
            for one in &given[1..] {
                if matches!(one, Given::One(LiteralValue::Empty)) {
                    return Some(unanswered("a payment that is an empty cell"));
                }
                for amount in numbers(one)? {
                    period += 1;
                    total += amount / power(1.0 + rate, f64::from(period));
                }
            }
            is(total)
        }
        "RATE" => {
            let part = |at| if given.len() > at { number(at).or(Some(0.0)) } else { Some(0.0) };
            let (periods, payment, now) = (number(0)?, number(1)?, part(2)?);
            let (then, is_early) = (part(3)?, part(4)? != 0.0);
            if !(1.0..=1_200.0).contains(&periods) {
                return Some(unanswered("the rate of very many payments"));
            }
            rate_of(number(5).unwrap_or(0.1), |rate| {
                let log = rate.ln_1p();
                let growth = (periods * log).exp_m1();
                let sum = if rate == 0.0 { periods } else { growth / rate };
                let early = if is_early { 1.0 + rate } else { 1.0 };
                now * (1.0 + growth) + payment * early * sum + then
            })
        }
        "IRR" => {
            let flows = numbers(given.first()?)?;
            let turns = |flows: &[f64]| {
                let signs = flows.iter().filter(|n| **n != 0.0).map(|n| *n > 0.0);
                signs.clone().zip(signs.skip(1)).filter(|(a, b)| a != b).count()
            };
            match turns(&flows) {
                0 => of(Num),
                1 => rate_of(number(1).unwrap_or(0.1), |rate| {
                    flows.iter().rev().fold(0.0, |later, flow| later / (1.0 + rate) + flow)
                }),
                _ => Some(unanswered("a rate that several numbers may be")),
            }
        }
        "NPER" if number(0)? == 0.0 && number(1)? == 0.0 => of(Div),
        "PMT" | "PV" | "FV" | "IPMT" | "PPMT" | "CUMIPMT" | "CUMPRINC" => {
            let mut all = [0.0; 6];
            for (at, one) in all.iter_mut().enumerate().take(given.len()) {
                *one = if matches!(given[at], Given::Omitted) { 0.0 } else { number(at)? };
            }
            money(name, all).map_or_else(|kind| Some(error(kind)), is)
        }
        "EFFECT" | "NOMINAL" => {
            let (rate, periods) = (number(0)?, number(1)?.trunc());
            if rate <= 0.0 || periods < 1.0 {
                return of(Num);
            }
            is(if name == "EFFECT" {
                power(1.0 + rate / periods, periods) - 1.0
            } else {
                periods * (power(1.0 + rate, 1.0 / periods) - 1.0)
            })
        }
        "REPLACE" => {
            let text = units(&one(0)?)?;
            let (from, count) = (number(1)?.trunc(), number(2)?.trunc());
            if from < 1.0 || count < 0.0 {
                return of(Value);
            }
            let start = (from as usize - 1).min(text.len());
            let end = start.saturating_add(count as usize).min(text.len());
            Some(as_text([&text[..start], &units(&one(3)?)?, &text[end..]].concat()))
        }
        "CONCAT" => joined(given, &[], true),
        "TEXTJOIN" => {
            let between = units(&one(0)?)?;
            if matches!(given[0], Given::List(_)) || given[0].is_several() {
                return Some(unanswered("several texts to put between others"));
            }
            joined(given.get(2..)?, &between, number(1)? != 0.0)
        }
        _ => None,
    }
}

/// The sine and the cosine of `angle`. Excel takes whole quarter turns off with the 64 bits of pi that the
/// floating-point unit has, so that the sine of `PI()` is 1.22514845490862E-16 and not a little less.
fn turned(angle: f64) -> (f64, f64) {
    use std::f64::consts::FRAC_PI_2;
    /// What those 64 bits are more than the 53 of a number, for a quarter turn.
    const REST: f64 = 282.5 / (1u64 << 62) as f64;
    let quarters = (angle / FRAC_PI_2).round();
    let taken = quarters * FRAC_PI_2;
    let cut = quarters.mul_add(FRAC_PI_2, -taken) + quarters * REST;
    let near = angle - taken;
    let left = near - cut;
    let lost = (near - left) - cut;
    let (sine, cosine) = left.sin_cos();
    let (sine, cosine) = (sine + cosine * lost, cosine - sine * lost);
    match quarters.rem_euclid(4.0) as u8 {
        0 => (sine, cosine),
        1 => (cosine, -sine),
        2 => (-sine, -cosine),
        _ => (-cosine, sine),
    }
}

fn is_or(n: Result<f64, ExcelErrorKind>) -> Option<LiteralValue> {
    Some(n.map_or_else(error, LiteralValue::Number))
}

/// The numbers among cells or in a list, row by row. `None` for a value that is none.
fn numbers(given: &Given) -> Option<Vec<f64>> {
    match given {
        Given::Cells(cells) => Some(cells.filled().filter_map(|(_, _, v)| number_of(v)).collect()),
        Given::List(list) => Some(list.values.iter().filter_map(number_of).collect()),
        Given::Omitted => Some(vec![0.0]),
        Given::One(LiteralValue::Boolean(b)) => Some(vec![f64::from(u8::from(*b))]),
        Given::One(v) => Some(vec![number_of(v)?]),
    }
}

fn all_numbers(given: &[Given]) -> Option<Vec<f64>> {
    let all: Option<Vec<Vec<f64>>> = given.iter().map(numbers).collect();
    Some(all?.concat())
}

/// The functions that need nothing but the numbers among `given`, for cells and for rules. The engine
/// comes to the same, but each number has to be written into its question, which takes forty times as
/// long: a column of running maxima would take minutes. `None` where a single value is no number, where
/// an error is among them, and for every other function.
pub fn of_numbers(name: &str, given: &[Given]) -> Option<LiteralValue> {
    let is_placed = matches!(name, "LARGE" | "SMALL");
    if !is_placed && !matches!(name, "MAX" | "MIN" | "MEDIAN" | "PRODUCT" | "SUMSQ") {
        return None;
    }
    let (values, place) = given.split_at(if is_placed { 1 } else { given.len() });
    // A list has a text without anything in it where something was passed over.
    let is_plain = |v: &LiteralValue| match v {
        LiteralValue::Text(t) => t.is_empty(),
        other => number_of(other).is_some(),
    };
    let mut all = Vec::new();
    for one in values {
        match one {
            Given::One(v) => all.push(number_of(v)?),
            Given::List(list) if list.values.iter().all(is_plain) => all.extend(numbers(one)?),
            Given::Cells(cells)
                if !cells.filled().any(|(_, _, v)| matches!(v, LiteralValue::Error(_))) =>
            {
                all.extend(numbers(one)?)
            }
            _ => return None,
        }
    }
    let count = all.len();
    if matches!(name, "MEDIAN" | "LARGE" | "SMALL") {
        all.sort_unstable_by(f64::total_cmp);
    }
    let n = match name {
        "PRODUCT" if count > 0 => all.iter().product(),
        "SUMSQ" => all.iter().map(|n| n * n).sum(),
        "MAX" => all.iter().copied().reduce(f64::max).unwrap_or(0.0),
        "MIN" => all.iter().copied().reduce(f64::min).unwrap_or(0.0),
        "MEDIAN" if count % 2 == 1 => all[count / 2],
        "MEDIAN" if count > 0 => (all[count / 2 - 1] + all[count / 2]) / 2.0,
        "LARGE" | "SMALL" => {
            let place = match place {
                [Given::One(place)] => number_of(place)?,
                _ => return None,
            };
            if place < 1.0 || place > count as f64 || place.fract() != 0.0 {
                return None;
            }
            all[if name == "LARGE" { count - place as usize } else { place as usize - 1 }]
        }
        _ => return None,
    };
    n.is_finite().then_some(LiteralValue::Number(n))
}

/// The number below which `part` of the others lie, and between two of them a part of the way.
fn percentile(mut numbers: Vec<f64>, part: f64) -> Result<f64, ExcelErrorKind> {
    if numbers.is_empty() || !(0.0..=1.0).contains(&part) {
        return Err(ExcelErrorKind::Num);
    }
    numbers.sort_unstable_by(f64::total_cmp);
    // Counted from 1, which decides the last bit.
    let place = part * (numbers.len() - 1) as f64 + 1.0;
    let below = numbers[place.floor() as usize - 1];
    let above = numbers[(place.floor() as usize).min(numbers.len() - 1)];
    Ok(below + place.fract() * (above - below))
}

/// The power as Excel raises it to a whole number: by squares, from the last binary digit on.
pub fn power(base: f64, exponent: f64) -> f64 {
    const MOST: f64 = 1e9;
    if exponent.abs() > MOST {
        unanswered("a power of more than a thousand million");
        return f64::NAN;
    }
    if exponent.fract() != 0.0 {
        return base.powf(exponent);
    }
    let (mut square, mut left, mut product) = (base, exponent.abs() as u64, 1.0);
    while left > 0 {
        if left & 1 == 1 {
            product *= square;
        }
        left >>= 1;
        square *= square;
    }
    if exponent < 0.0 {
        1.0 / product
    } else {
        product
    }
}

/// The rate at which `worth` is nothing, searched from `guess` on. Excel searches it too and gives up
/// after twenty steps, so only what is found in fewer is an answer, and close to where one begins.
fn rate_of(guess: f64, worth: impl Fn(f64) -> f64) -> Option<LiteralValue> {
    const STEPS: usize = 12;
    const ASIDE: f64 = 1e-6;
    let mut rate = guess;
    for _ in 0..STEPS {
        let slope = (worth(rate + ASIDE) - worth(rate - ASIDE)) / (2.0 * ASIDE);
        let step = worth(rate) / slope;
        rate -= step;
        if !(-0.5..=1.0).contains(&rate) {
            break;
        }
        if step.abs() < 1e-12 {
            return Some(LiteralValue::Number(rate));
        }
    }
    Some(unanswered("a rate that is hard to find"))
}

/// Loans and savings with equal payments. `all` are the arguments, and 0 for one that is left out.
fn money(name: &str, all: [f64; 6]) -> Result<f64, ExcelErrorKind> {
    use ExcelErrorKind::{Div, Num};
    /// What `periods` payments come to, and what is there at the start.
    fn later(rate: f64, periods: f64, payment: f64, now: f64, is_early: bool) -> f64 {
        if rate == 0.0 {
            return -(now + payment * periods);
        }
        let growth = power(1.0 + rate, periods);
        let early = if is_early { 1.0 + rate } else { 1.0 };
        -(payment * early * ((growth - 1.0) / rate) + now * growth)
    }
    /// What is left of 1 after `periods` less 1: with a logarithm, unlike the powers above.
    fn shrunk(rate: f64, periods: f64) -> f64 {
        (-periods * rate.ln_1p()).exp_m1()
    }
    fn payment(rate: f64, periods: f64, now: f64, then: f64, is_early: bool) -> f64 {
        if rate == 0.0 {
            return -(now + then) / periods;
        }
        let early = if is_early { 1.0 + rate } else { 1.0 };
        -rate * ((now + then) / -shrunk(rate, periods) - then) / early
    }
    fn interest(rate: f64, at: f64, periods: f64, now: f64, then: f64, is_early: bool) -> f64 {
        if at == 1.0 {
            return if is_early { 0.0 } else { -now * rate };
        }
        if rate == 0.0 {
            return 0.0;
        }
        let early = if is_early { 1.0 + rate } else { 1.0 };
        let left = shrunk(rate, periods + 1.0 - at) / shrunk(rate, periods);
        -rate * ((now + then) * left - then) / early
    }
    fn principal(rate: f64, at: f64, periods: f64, now: f64, then: f64, is_early: bool) -> f64 {
        if rate == 0.0 || is_early && at == 1.0 {
            return payment(rate, periods, now, then, is_early);
        }
        let early = if is_early { 1.0 + rate } else { 1.0 };
        let left = ((at - 1.0 - periods) * rate.ln_1p()).exp();
        (now + then) * rate * left / shrunk(rate, periods) / early
    }
    let [rate, a, b, c, d, e] = all;
    match name {
        "FV" => Ok(later(rate, a, b, c, d != 0.0)),
        "PMT" if a == 0.0 => Err(Num),
        "PMT" => Ok(payment(rate, a, b, c, d != 0.0)),
        "PV" if rate == 0.0 => Ok(-(c + b * a)),
        "PV" => {
            let growth = power(1.0 + rate, a);
            if growth == 0.0 {
                return Err(Div);
            }
            let early = if d != 0.0 { 1.0 + rate } else { 1.0 };
            Ok(-(c + b * ((growth - 1.0) * early / rate)) / growth)
        }
        "IPMT" | "PPMT" => {
            // A part of a period is nowhere defined, and Excel gives a number for it.
            if a < 1.0 || a >= b + 1.0 || b <= 0.0 {
                return Err(Num);
            }
            if a.fract() != 0.0 || b.fract() != 0.0 {
                unanswered("a payment within a period");
                return Err(Num);
            }
            Ok(if name == "IPMT" {
                interest(rate, a, b, c, d, e != 0.0)
            } else {
                principal(rate, a, b, c, d, e != 0.0)
            })
        }
        _ => {
            const MOST: f64 = 100_000.0;
            let (periods, now) = (a.trunc(), b);
            let (from, to, is_early) = (c.trunc(), d.trunc(), e != 0.0);
            let is_wrong = rate <= 0.0 || periods <= 0.0 || now <= 0.0 || from < 1.0 || from > to;
            if is_wrong || to > periods || e != 0.0 && e != 1.0 {
                return Err(Num);
            }
            if to > MOST || [a, c, d].iter().any(|n| n.fract() != 0.0) {
                unanswered("payments within periods");
                return Err(Num);
            }
            let paid: f64 = (from as u32..=to as u32)
                .map(|at| principal(rate, f64::from(at), periods, now, 0.0, is_early))
                .sum();
            let all = (to - from + 1.0) * payment(rate, periods, now, 0.0, is_early);
            Ok(if name == "CUMIPMT" { all - paid } else { paid })
        }
    }
}

/// The year, the month and the day of a serial from March 1900 on.
fn civil(serial: f64, dates: DateSystem) -> (i64, i64, i64) {
    let serial = serial as i64 + if dates == DateSystem::Excel1904 { 1_462 } else { 0 };
    // Days since 1 March of the year 0, March being the first month: 1 March 1900 is serial 61.
    const TO_1900: i64 = 365 * 1900 + 1900 / 4 - 1900 / 100 + 1900 / 400;
    let days = serial - 61 + TO_1900;
    let era = days / 146_097;
    let of_era = days % 146_097;
    let year = (of_era - of_era / 1_460 + of_era / 36_524 - of_era / 146_096) / 365;
    let of_year = of_era - (365 * year + year / 4 - year / 100);
    let month = (5 * of_year + 2) / 153;
    let day = of_year - (153 * month + 2) / 5 + 1;
    let month = if month < 10 { month + 3 } else { month - 9 };
    (year + 400 * era + i64::from(month <= 2), month, day)
}

/// The day of a date in a count that begins with 1 March of the year 0. A 29 February that its year does
/// not have is the 1 March.
fn day_of((year, month, day): (i64, i64, i64)) -> i64 {
    let (year, month) = if month <= 2 { (year - 1, month + 9) } else { (year, month - 3) };
    365 * year + year / 4 - year / 100 + year / 400 + (153 * month + 2) / 5 + day - 1
}

/// `DATEDIF(…,"yd")`: the days between two dates as if no year lay between them. Excel lays the later one
/// into the year of the first, or into the next. Only where it is in March, on an earlier day than the
/// first has, the first one is laid into its year.
fn days_of_year(from: (i64, i64, i64), to: (i64, i64, i64)) -> f64 {
    let days = if to.1 == 3 && to.2 < from.2 {
        let last = day_of(to);
        let first = day_of((to.0, from.1, from.2));
        last - if first > last { day_of((to.0 - 1, from.1, from.2)) } else { first }
    } else {
        let first = day_of(from);
        let last = day_of((from.0, to.1, to.2));
        (if last < first { day_of((from.0 + 1, to.1, to.2)) } else { last }) - first
    };
    days as f64
}

/// The days between two dates where every month has thirty. `is_share` is the way `YEARFRAC` counts,
/// which takes the end of February for the thirtieth on both sides.
fn days_360(from: (i64, i64, i64), to: (i64, i64, i64), is_european: bool, is_share: bool) -> f64 {
    let is_last = |(year, month, day): (i64, i64, i64)| {
        let is_leap = year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
        month == 2 && day == 28 + i64::from(is_leap)
    };
    let ((y1, m1, mut d1), (y2, mut m2, mut d2)) = (from, to);
    if is_european {
        (d1, d2) = (d1.min(30), d2.min(30));
    } else {
        if is_share && is_last(from) && is_last(to) {
            d2 = 30;
        }
        if is_last(from) || d1 == 31 {
            d1 = 30;
        }
        if d2 == 31 {
            if is_share && from.2 >= 30 || !is_share && d1 == 30 {
                d2 = 30;
            } else if !is_share {
                (d2, m2) = (1, m2 + 1);
            }
        }
    }
    (360 * (y2 - y1) + 30 * (m2 - m1) + d2 - d1) as f64
}

/// A text, a number or a truth value as the units of its text.
fn units(v: &LiteralValue) -> Option<Vec<u16>> {
    let text = match v {
        LiteralValue::Text(t) => t.clone(),
        LiteralValue::Empty => String::new(),
        LiteralValue::Boolean(b) => if *b { "TRUE" } else { "FALSE" }.to_string(),
        other => write_number(number_of(other)?),
    };
    Some(text.encode_utf16().collect())
}

fn as_text(units: Vec<u16>) -> LiteralValue {
    if units.len() > LONGEST {
        return error(ExcelErrorKind::Value);
    }
    String::from_utf16(&units).map_or_else(
        |_| unanswered("a piece of a text that ends inside a character"),
        LiteralValue::Text,
    )
}

/// Texts one after the other, a range row by row. An empty one may be passed over.
fn joined(given: &[Given], between: &[u16], passes_empty: bool) -> Option<LiteralValue> {
    let (mut all, mut is_first) = (Vec::new(), true);
    let mut add = |v: &LiteralValue| -> Option<bool> {
        let text = units(v)?;
        if !(text.is_empty() && passes_empty) {
            if !is_first {
                all.extend_from_slice(between);
            }
            all.extend(text);
            is_first = false;
        }
        Some(all.len() <= LONGEST)
    };
    for one in given {
        let fits = match one {
            Given::Omitted => add(&LiteralValue::Empty)?,
            Given::One(v) => add(v)?,
            Given::List(list) => {
                let mut fits = true;
                for v in &list.values {
                    fits = fits && add(v)?;
                }
                fits
            }
            Given::Cells(cells) if passes_empty => {
                let mut fits = true;
                for (_, _, v) in cells.filled() {
                    fits = fits && add(v)?;
                }
                fits
            }
            Given::Cells(cells) => {
                let mut fits = cells.block.count() <= LONGEST as u64 + 1;
                for i in 0..cells.block.rows {
                    for j in 0..cells.block.columns {
                        fits = fits && add(cells.at(i, j))?;
                    }
                }
                fits
            }
        };
        if !fits {
            return Some(error(ExcelErrorKind::Value));
        }
    }
    Some(as_text(all))
}
