//! Where the engine's answer is not Excel's, and the small functions that put it right.
//!
//! The engine evaluates every expression (ADR-002: Rendlio has no formula engine of its own). Some
//! of its operators and argument conversions differ from Excel's, though, and a rule whose
//! comparison differs paints other cells without a word. [`correct`] rewrites the parsed tree so
//! that those places call one of the functions below, under the reserved prefix [`PREFIX`]. They read
//! what is given to them ([`answer`]) and never go through the engine, which would copy every cell of
//! a range first. A rule cannot call them itself: no such name is in the published profile, so
//! FS-11 §2.7 (c) row 1 refuses it.
//!
//! Every difference was measured in Excel 16.0.20625 on 2026-12-29; `spec/fixtures/REC/
//! format-eval-rules` holds a rule for each with the cells Excel paints. In short:
//!
//! * numbers are equal when their first **15 digits** are, and `INT` or `ROUNDDOWN` cut them that way
//!   too: `ROUNDDOWN(100*0.29,0)` is 29 and not 28. Other functions cut in ways of their own ([`near`]);
//! * of two texts the first letter that differs says which one is less ([`text_order`]);
//! * a rule that is one difference is nothing where the difference is: 0.1+0.2-0.3 paints no cell;
//! * a number is less than any text and a text less than TRUE, whatever they look like; an empty
//!   cell is `0`, `""` or FALSE, as its neighbour asks;
//! * a text counts as the number in it, or has none, or only Excel knows ([`crate::reading`]);
//! * `&` writes at most 15 digits, and hands an error on;
//! * `AND` and `OR` pass over texts and empty cells, and look at every argument; `SUMPRODUCT` takes
//!   TRUE and every text for 0; the functions of the old add-in, `EDATE` or `ISEVEN`, take no truth value;
//! * a text has as many characters as it has UTF-16 units, and `TRIM` cuts spaces only;
//! * day 0 is 0 January 1900, its week is one of Excel's own, and no day comes after the year 9999.
//!
//! What a call hands back is [`crate::evaluate`]'s, and what `COUNTIF` counts [`crate::criteria`]'s.

use std::cell::RefCell;
use std::cmp::Ordering;

use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{ASTNode, ASTNodeType};

use crate::cells::fold;
use crate::given::{size_of_all, Given, List};
use crate::lookup::LONGEST;
use crate::pattern::{self, Pattern};
use crate::preflight::plain_name;
use crate::reading::{is_day, read, Reading};
use crate::reanchor::{children, map_children};
use crate::shape::{is_handed_back, takes_all};

/// The names of the functions here begin with this. The engine knows none of them.
pub const PREFIX: &str = "RENDLIO.";

/// What stands before the name of a call that [`expand`] writes out once its arguments are values or
/// references. Its correction reads one of them twice, and in the tree of the rule that would double
/// `DAY(DAY(DAY(…)))` with every level.
pub const LATER: &str = "RENDLIO.LATER.";

/// The significant digits Excel keeps when it compares, rounds or writes a number.
const DIGITS: usize = 15;

/// The longest number `&` writes without an exponent, in characters.
const LONGEST_PLAIN: i32 = 20;

thread_local! {
    /// Why a function here could not answer as Excel does, since the last [`take_unanswered`].
    ///
    /// Not an error value, because `IFERROR` would swallow one and the rule would paint on an
    /// answer nobody has.
    static UNANSWERED: RefCell<Option<&'static str>> = const { RefCell::new(None) };
}

/// Whether there is one.
pub fn has_unanswered() -> bool {
    UNANSWERED.with(|u| u.borrow().is_some())
}

/// The first question these functions could not answer since the last call.
pub fn take_unanswered() -> Option<&'static str> {
    UNANSWERED.with(|u| u.borrow_mut().take())
}

pub fn unanswered(why: &'static str) -> LiteralValue {
    UNANSWERED.with(|u| {
        u.borrow_mut().get_or_insert(why);
    });
    LiteralValue::Error(ExcelError::new(ExcelErrorKind::Value))
}

// -- the functions ------------------------------------------------------------------------------

/// Whether an error is one Excel has, and not one of the engine's own failures.
pub fn is_excels(kind: ExcelErrorKind) -> bool {
    !matches!(kind, ExcelErrorKind::NImpl | ExcelErrorKind::Circ | ExcelErrorKind::Cancelled)
}

/// What `name`, one of the functions here, makes of `given`.
pub fn answer(name: &str, mut given: Vec<Given>, dates: DateSystem) -> Given {
    let of_each: fn(&LiteralValue, DateSystem) -> LiteralValue = match name {
        "RENDLIO.TEXT" => |v, _| to_text(v),
        "RENDLIO.OPERAND" => operand,
        "RENDLIO.NUMBER" => |v, dates| to_number(v, dates, true),
        "RENDLIO.NEAR" => near,
        "RENDLIO.PARITY" => parity,
        "RENDLIO.VALUE" => |v, dates| to_number(v, dates, false),
        "RENDLIO.NO_TRUTH" => no_truth,
        "RENDLIO.LOGICAL" => |v, _| to_logical(v),
        "RENDLIO.FILLED" | "RENDLIO.GIVEN" => |v, _| filled(v),
        "RENDLIO.ANY_DAY" => any_day,
        "RENDLIO.ZEROED" => |v, _| zeroed(v),
        "RENDLIO.LARGEST" => |v, _| rank(v, f64::ceil),
        "RENDLIO.SERIAL" => serial,
        "RENDLIO.DAY_OF" => day_of,
        "RENDLIO.SCALE" => |v, dates| places(v, dates, true),
        "RENDLIO.PLACES" => |v, dates| places(v, dates, false),
        "RENDLIO.EARLY" => early,
        "RENDLIO.LEAP_DAY" => leap_day,
        "RENDLIO.DATEVALUE" => date_value,
        "RENDLIO.VALUE_OF" => value_of,
        "RENDLIO.UPPER" => |v, _| in_letters(v, true),
        "RENDLIO.LOWER" => |v, _| in_letters(v, false),
        "RENDLIO.PROPER" => |v, _| in_words(v),
        "RENDLIO.TRIM" => |v, _| trim(v),
        "RENDLIO.UNITS" => |v, _| units(v),
        "RENDLIO.CHARACTERS" => |v, _| characters(v),
        _ => return of_all(name, given, dates),
    };
    given.swap_remove(0).map(|v| of_each(v, dates))
}

/// What a function makes of its arguments together.
fn of_all(name: &str, mut given: Vec<Given>, dates: DateSystem) -> Given {
    use Ordering::{Equal, Greater, Less};
    match name {
        "RENDLIO.EQ" => compare(&given, |o| o == Equal, false),
        "RENDLIO.NE" => compare(&given, |o| o != Equal, false),
        "RENDLIO.LT" => compare(&given, |o| o == Less, true),
        "RENDLIO.LE" => compare(&given, |o| o != Greater, true),
        "RENDLIO.GT" => compare(&given, |o| o == Greater, true),
        "RENDLIO.GE" => compare(&given, |o| o != Less, true),
        "RENDLIO.JOIN" => pairwise(&given, join),
        "RENDLIO.LAST_ADDED" => pairwise(&given, last_added),
        "RENDLIO.BASE" => pairwise(&given, base),
        "RENDLIO.DIVIDED" => pairwise(&given, divided),
        "RENDLIO.SMALLEST" => pairwise(&given, |place, count| match (place, number_of(count)) {
            // Cut down, and none where fewer numbers are there than were asked for before the cut.
            (LiteralValue::Number(n), Some(count)) if *n > count => error(ExcelErrorKind::Num),
            _ => rank(place, f64::floor),
        }),
        "RENDLIO.SAID" => pairwise(&given, |said, v| shown(said, v, dates)),
        "RENDLIO.PICK" => pick(&given),
        "RENDLIO.NUMBERS" => numbers_of(given.swap_remove(0), dates, false),
        "RENDLIO.COUNTED" => numbers_of(given.swap_remove(0), dates, true),
        "RENDLIO.LISTED" => listed(given.swap_remove(0)),
        "RENDLIO.EITHER" => either(given.swap_remove(0), false),
        "RENDLIO.EITHER_TRUTH" => either(given.swap_remove(0), true),
        "RENDLIO.AND" => Given::One(all_or_any(&given, true)),
        "RENDLIO.OR" => Given::One(all_or_any(&given, false)),
        "RENDLIO.XOR" => Given::One(odd_truths(&given)),
        "RENDLIO.DATED" => Given::One(dated(&given, dates)),
        "RENDLIO.DATEPART" => Given::One(date_part(&given, dates)),
        "RENDLIO.MONTHS_ON" => Given::One(months_on(&given, dates)),
        "RENDLIO.FIND" => Given::One(find_text(&given, false)),
        "RENDLIO.SEARCH" => Given::One(find_text(&given, true)),
        _ => unreachable!("only this module writes such a name: {name}"),
    }
}

/// One answer for each row and column that the arguments have together.
fn for_each(given: &[Given], f: impl Fn(usize, usize) -> LiteralValue) -> Given {
    let (rows, columns) = size_of_all(given);
    let places = (0..rows).flat_map(|i| (0..columns).map(move |j| (i, j)));
    Given::list(rows, columns, places.map(|(i, j)| f(i, j)).collect())
}

/// Two arguments pair by pair. One value goes with every cell of the other side; where one side is
/// shorter, the pair is `#N/A`.
pub fn pairwise(
    given: &[Given],
    f: impl Fn(&LiteralValue, &LiteralValue) -> LiteralValue,
) -> Given {
    for_each(given, |i, j| match (given[0].at(i, j), given[1].at(i, j)) {
        (Some(a), Some(b)) => f(a, b),
        _ => error(ExcelErrorKind::Na),
    })
}

/// `IF` over several cells: `PICK(the conditions, what stands where one holds, and where not)`.
fn pick(given: &[Given]) -> Given {
    let branch = |at: usize, i, j| match given.get(at) {
        Some(branch) => branch.at(i, j).map_or_else(|| error(ExcelErrorKind::Na), filled),
        None => LiteralValue::Boolean(false),
    };
    for_each(given, |i, j| match given[0].at(i, j).map(to_logical) {
        Some(LiteralValue::Boolean(false) | LiteralValue::Empty) => branch(2, i, j),
        Some(LiteralValue::Boolean(true)) => branch(1, i, j),
        Some(e @ LiteralValue::Error(_)) => e,
        Some(other) => match number_of(&other) {
            Some(n) => branch(if n != 0.0 { 1 } else { 2 }, i, j),
            None => error(ExcelErrorKind::Value),
        },
        None => error(ExcelErrorKind::Na),
    })
}

/// The first error of two values, the left one before the right.
fn error_of(a: &LiteralValue, b: &LiteralValue) -> Option<LiteralValue> {
    [a, b].into_iter().find(|v| matches!(v, LiteralValue::Error(_))).cloned()
}

pub fn number_of(v: &LiteralValue) -> Option<f64> {
    match v {
        LiteralValue::Text(_)
        | LiteralValue::Boolean(_)
        | LiteralValue::Empty
        | LiteralValue::Error(_) => None,
        other => other.as_serial_number(),
    }
}

/// A number as Excel reads it to compare or to cut: its first 15 digits. Those of the very largest
/// ones make a number past the last there is, and Excel compares these to the last bit.
pub fn first_digits(n: f64) -> f64 {
    let digits = format!("{n:.*e}", DIGITS - 1).parse();
    digits.ok().filter(|digits: &f64| digits.is_finite()).unwrap_or(n)
}

/// The lowest and the highest number with the first 15 digits of `n`, which has no more of them.
pub fn digits_of(n: f64) -> (f64, f64) {
    if n == 0.0 {
        return (0.0, 0.0);
    }
    let half = 0.5 * 10f64.powi(n.abs().log10().floor() as i32 - (DIGITS as i32 - 1));
    let edge = |from: f64, out: fn(f64) -> f64, back: fn(f64) -> f64| {
        // Beside the largest number there is none, and past it no step leads on.
        let mut at = from.clamp(f64::MIN, f64::MAX);
        while first_digits(at) != n {
            at = back(at);
        }
        while out(at).is_finite() && first_digits(out(at)) == n {
            at = out(at);
        }
        at
    };
    (edge(n - half, f64::next_down, f64::next_up), edge(n + half, f64::next_up, f64::next_down))
}

/// A number as Excel takes it out of a formula: what is written past its 15 digits is cut off.
fn typed(n: f64) -> f64 {
    let written = format!("{n:e}");
    let (digits, exponent) = written.split_once('e').unwrap_or((&written, "0"));
    if digits.chars().filter(char::is_ascii_digit).count() <= DIGITS {
        return n;
    }
    // The point stands after the first digit.
    let kept = DIGITS + 1 + usize::from(n < 0.0);
    format!("{}e{exponent}", &digits[..kept]).parse().unwrap_or(n)
}

/// Whether `text`, a formula, holds a number that [`typed`] cannot put right: its digits past the
/// 15th are gone once the parser has rounded it, `1.9999999999999999` to 2.
pub fn has_lost_digits(text: &str) -> bool {
    let significant = |t: &str| {
        let digits = t.split(['e', 'E']).next().unwrap_or(t).replace(['.', '-'], "");
        digits.trim_matches('0').len()
    };
    // Every second piece stands between quotes, in a text or in the name of a sheet.
    text.split(['"', '\'']).step_by(2).any(|piece| {
        piece.split(|c: char| !c.is_ascii_digit() && c != '.').any(|number| {
            significant(number) > DIGITS
                && number.parse::<f64>().is_ok_and(|n| significant(&format!("{n:e}")) <= DIGITS)
        })
    })
}

fn compare(given: &[Given], holds: fn(Ordering) -> bool, ordered: bool) -> Given {
    pairwise(given, |a, b| {
        error_of(a, b).unwrap_or_else(|| match order(a, b, ordered) {
            Some(o) => LiteralValue::Boolean(holds(o)),
            None => unanswered("which of two texts with signs or accents in them comes first"),
        })
    })
}

/// The signs that come before the digits, in Excel's order. The digits come before the letters.
const SIGNS: &str = " !\"#$%&()*,./:;?@[\\]^_`{|}~+<=>";

/// Which of two texts comes first, as far as it can be said without Excel's own tables. The first
/// letter that differs decides; where none does, an accent, and then a `-` or a `'`, which are
/// passed over until then: `coop`, `co-op`, `coor`.
pub fn text_order(a: &str, b: &str) -> Option<Ordering> {
    /// The letter without its accent.
    fn plain(c: char) -> char {
        const ACCENTS: [(&str, char); 8] = [
            ("àáâãäå", 'a'),
            ("ç", 'c'),
            ("èéêë", 'e'),
            ("ìíîï", 'i'),
            ("ñ", 'n'),
            ("òóôõö", 'o'),
            ("ùúûü", 'u'),
            ("ýÿ", 'y'),
        ];
        ACCENTS.iter().find(|(with, _)| with.contains(c)).map_or(c, |(_, without)| *without)
    }
    fn weight(c: char) -> Option<usize> {
        let of_letter = || c.is_ascii_alphanumeric().then(|| SIGNS.len() + c as usize);
        SIGNS.find(c).or_else(of_letter)
    }
    let is_passed = |c: &char| matches!(c, '-' | '\'');
    if a.is_ascii() && b.is_ascii() {
        // Most pairs differ in one of the first letters, and a long column has many pairs.
        fn letters(t: &str) -> impl Iterator<Item = char> + '_ {
            t.bytes().filter(|b| !b"-'".contains(b)).map(|b| b.to_ascii_lowercase().into())
        }
        if let Some((c, d)) = letters(a).zip(letters(b)).find(|(c, d)| c != d) {
            return Some(weight(c)?.cmp(&weight(d)?));
        }
    }
    let (a, b) = (a.to_lowercase(), b.to_lowercase());
    if a == b {
        return Some(Ordering::Equal);
    }
    let letters = |t: &str| t.chars().filter(|c| !is_passed(c)).collect::<Vec<_>>();
    let (x, y) = (letters(&a), letters(&b));
    for (c, d) in x.iter().zip(&y).filter(|(c, d)| c != d) {
        let (c, d) = (weight(plain(*c))?, weight(plain(*d))?);
        if c != d {
            return Some(c.cmp(&d));
        }
    }
    let has_accent = |t: &[char]| t.iter().any(|c| plain(*c) != *c);
    let has_passed = |t: &str| t.chars().any(|c| is_passed(&c));
    let order = x.len().cmp(&y.len()).then(has_accent(&x).cmp(&has_accent(&y)));
    match order {
        Ordering::Equal if x == y && has_passed(&a) != has_passed(&b) => {
            Some(has_passed(&a).cmp(&has_passed(&b)))
        }
        Ordering::Equal => None,
        order => Some(order),
    }
}

/// Excel's order of two values that are not errors, and unless it is asked whether they are equal
/// only (`ordered`). `None` where only its own tables could say.
pub fn order(a: &LiteralValue, b: &LiteralValue, ordered: bool) -> Option<Ordering> {
    /// A number, a text or a truth value; an empty cell is the lowest of whatever it meets.
    fn kind(v: &LiteralValue) -> u8 {
        match v {
            LiteralValue::Empty => 0,
            LiteralValue::Text(_) => 2,
            LiteralValue::Boolean(_) => 3,
            _ => 1,
        }
    }
    let (ka, kb) = (kind(a), kind(b));
    let kinds = match (ka, kb) {
        (0, _) | (_, 0) => ka.max(kb),
        _ if ka != kb => return Some(ka.cmp(&kb)),
        _ => ka,
    };
    Some(match kinds {
        0 => Ordering::Equal,
        1 => {
            // The engine makes a negative zero of `-A1`, and Excel knows one zero.
            let number = |v| number_of(v).unwrap_or(0.0) + 0.0;
            let (x, y) = (number(a), number(b));
            // Far enough apart the digits cannot agree, and most pairs are.
            if (x - y).abs() > 1e-13 * x.abs().max(y.abs()) {
                x.total_cmp(&y)
            } else {
                first_digits(x).total_cmp(&first_digits(y))
            }
        }
        2 => {
            fn text(v: &LiteralValue) -> &str {
                match v {
                    LiteralValue::Text(t) => t,
                    _ => "",
                }
            }
            let (x, y) = (text(a), text(b));
            if ordered {
                return text_order(x, y);
            }
            // Most pairs are one letter against another, and a long range has many.
            let is_equal = if x.is_ascii() && y.is_ascii() {
                x.eq_ignore_ascii_case(y)
            } else {
                fold(x) == fold(y)
            };
            if is_equal {
                Ordering::Equal
            } else {
                Ordering::Less
            }
        }
        _ => {
            let truth = |v: &LiteralValue| matches!(v, LiteralValue::Boolean(true));
            truth(a).cmp(&truth(b))
        }
    })
}

fn join(a: &LiteralValue, b: &LiteralValue) -> LiteralValue {
    error_of(a, b).unwrap_or_else(|| LiteralValue::Text(written(a) + &written(b)))
}

/// A value as `&` writes it.
fn written(v: &LiteralValue) -> String {
    match v {
        LiteralValue::Text(t) => t.clone(),
        LiteralValue::Boolean(b) => if *b { "TRUE" } else { "FALSE" }.to_string(),
        _ => number_of(v).map_or_else(String::new, write_number),
    }
}

/// A number with at most 15 digits: plain while that takes 20 characters or fewer, else with an
/// exponent of at least two digits.
pub fn write_number(n: f64) -> String {
    let scientific = format!("{:.*e}", DIGITS - 1, n.abs());
    let (mantissa, exponent) = scientific.split_once('e').unwrap_or((&scientific, "0"));
    let digits = mantissa.replace('.', "");
    let digits = digits.trim_end_matches('0');
    if digits.is_empty() {
        return "0".to_string();
    }
    let exponent: i32 = exponent.parse().unwrap_or(0);
    let count = digits.len() as i32;
    let sign = if n < 0.0 { "-" } else { "" };
    let plain_length = match exponent {
        e if e < 0 => 1 - e + count,
        e if e + 1 >= count => e + 1,
        _ => count + 1,
    };
    if plain_length > LONGEST_PLAIN {
        let (first, rest) = digits.split_at(1);
        let point = if rest.is_empty() { "" } else { "." };
        let direction = if exponent < 0 { '-' } else { '+' };
        return format!("{sign}{first}{point}{rest}E{direction}{:02}", exponent.abs());
    }
    if exponent < 0 {
        format!("{sign}0.{}{digits}", "0".repeat((-exponent - 1) as usize))
    } else if exponent + 1 >= count {
        format!("{sign}{digits}{}", "0".repeat((exponent + 1 - count) as usize))
    } else {
        let (whole, part) = digits.split_at((exponent + 1) as usize);
        format!("{sign}{whole}.{part}")
    }
}

/// What a function that takes a text is given for a number or a truth value.
fn to_text(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Error(_) | LiteralValue::Text(_) | LiteralValue::Empty => v.clone(),
        other => LiteralValue::Text(written(other)),
    }
}

/// What a function that takes a number is given for one, cut at 15 digits where Excel cuts it. A
/// truth value stays one: the engine and most functions take TRUE for 1.
pub fn to_number(v: &LiteralValue, dates: DateSystem, by_digits: bool) -> LiteralValue {
    let number = |n: f64| LiteralValue::Number(if by_digits { first_digits(n) } else { n });
    match v {
        LiteralValue::Empty => LiteralValue::Number(0.0),
        LiteralValue::Text(text) => match read(text, dates) {
            Reading::Number(n) => number(n),
            Reading::No => error(ExcelErrorKind::Value),
            Reading::Unsure => {
                unanswered("a number that Excel may read in a text, as a date or an amount")
            }
        },
        other => number_of(other).map_or_else(|| other.clone(), number),
    }
}

/// The whole number that `INDEX`, `LEFT` or `DATE` makes of one. A little below the next one it is that,
/// and where the little ends is known within these two only.
pub fn near(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    const NEAR: f64 = 2e-7;
    const FAR: f64 = 5e-7;
    let v = match v {
        LiteralValue::Boolean(b) => LiteralValue::Number(f64::from(u8::from(*b))),
        other => to_number(other, dates, false),
    };
    match number_of(&v).map(|n| (n, n.ceil() - n)) {
        Some((n, gap)) if gap <= NEAR => LiteralValue::Number(n.ceil()),
        Some((_, gap)) if gap < FAR => unanswered("a number just below a whole one"),
        Some((n, _)) => LiteralValue::Number(n.floor()),
        None => v,
    }
}

/// One side of `+`, `-`, `*`, `/` or `^`. Only a text needs reading.
fn operand(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match v {
        LiteralValue::Text(_) => to_number(v, dates, false),
        other => other.clone(),
    }
}

/// What `ISEVEN` and `ISODD` are given: they take a number for the next whole one from closer by.
fn parity(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    let v = no_truth(v, dates);
    match number_of(&v) {
        // From 2^53 on every number is even, and the engine runs out of digits.
        Some(n) if n.abs() >= 9_007_199_254_740_992.0 => LiteralValue::Number(0.0),
        Some(n) if n.ceil() - n <= 1.2e-10 => LiteralValue::Number(n.ceil()),
        _ => v,
    }
}

/// What the functions of the old add-in are given, `EDATE`, `EOMONTH`, `WORKDAY`, `NETWORKDAYS` and
/// `WEEKNUM`.
fn no_truth(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match v {
        LiteralValue::Boolean(_) => error(ExcelErrorKind::Value),
        other => to_number(other, dates, false),
    }
}

/// What `SUMPRODUCT` multiplies: a truth value and a text are 0.
fn zeroed(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Boolean(_) | LiteralValue::Text(_) | LiteralValue::Empty => {
            LiteralValue::Number(0.0)
        }
        other => other.clone(),
    }
}

/// An empty cell among computed values is 0.
pub fn filled(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Empty => LiteralValue::Number(0.0),
        other => other.clone(),
    }
}

/// Whether `total`, what is left of `before` after the last addition, is nothing to Excel: 50 binary
/// places or more below it.
pub fn vanishes(before: f64, total: f64) -> bool {
    let exponent = |n: f64| i64::from((n.abs().to_bits() >> 52) as u32);
    before != 0.0 && total != 0.0 && exponent(before) - exponent(total) >= 50
}

/// `LAST_ADDED(left side, sum)`: the value of a rule that is one `+` or `-`.
fn last_added(before: &LiteralValue, total: &LiteralValue) -> LiteralValue {
    match (number_of(before), number_of(total)) {
        (Some(b), Some(t)) if vanishes(b, t) => LiteralValue::Number(0.0),
        _ => total.clone(),
    }
}

/// The left side of `^`, where the right one lets the engine answer as Excel does.
fn base(left: &LiteralValue, right: &LiteralValue) -> LiteralValue {
    let number = |v: &LiteralValue| match v {
        LiteralValue::Empty => Some(0.0),
        LiteralValue::Boolean(b) => Some(f64::from(u8::from(*b))),
        other => number_of(other),
    };
    match (number(left), number(right)) {
        (Some(b), Some(e)) if b == 0.0 && e == 0.0 => error(ExcelErrorKind::Num),
        (Some(b), Some(e)) if b == 0.0 && e < 0.0 => error(ExcelErrorKind::Div),
        (Some(b), Some(e)) if b < 0.0 && e.fract() != 0.0 => {
            unanswered("a root of a negative number")
        }
        _ => left.clone(),
    }
}

/// Two sides of `^` as cells have it, each a number or what is no number.
pub fn raised(given: &[Given]) -> Given {
    pairwise(given, |left, right| {
        if let Some(error) = error_of(left, right) {
            return error;
        }
        let number = |v: &LiteralValue| match v {
            LiteralValue::Empty => Some(0.0),
            LiteralValue::Boolean(b) => Some(f64::from(u8::from(*b))),
            other => number_of(other),
        };
        match (number(&base(left, right)), number(right)) {
            (Some(left), Some(right)) => match crate::functions::power(left, right) {
                n if n.is_finite() => LiteralValue::Number(n),
                _ => error(ExcelErrorKind::Num),
            },
            _ => match base(left, right) {
                e @ LiteralValue::Error(_) => e,
                _ => error(ExcelErrorKind::Value),
            },
        }
    })
}

/// The number `MOD` divides. From about 2^40 times the divisor on Excel has no rest for it.
fn divided(number: &LiteralValue, by: &LiteralValue) -> LiteralValue {
    match (number_of(number), number_of(by)) {
        (Some(n), Some(d)) if d != 0.0 && (n / d).abs() >= 1e12 => {
            unanswered("the rest of a very large number")
        }
        _ => number.clone(),
    }
}

/// The place `LARGE` and `SMALL` count to: the one cuts a part of a place up, the other down.
fn rank(v: &LiteralValue, whole: fn(f64) -> f64) -> LiteralValue {
    match number_of(v) {
        Some(n) if n < 1.0 => error(ExcelErrorKind::Num),
        Some(n) => LiteralValue::Number(whole(n)),
        None => v.clone(),
    }
}

/// A day that a function works out or `TEXT` writes. In the 1904 system Excel goes on below the first
/// one, with a minus.
fn any_day(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    if dates == DateSystem::Excel1904 && number_of(v).is_some_and(|n| n < 0.0) {
        return unanswered("a day before the first of the 1904 date system");
    }
    serial(v, dates)
}

/// A day, or the error Excel has for one before the first or after the last.
fn serial(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match number_of(v) {
        Some(n) if !is_day(n, dates) => error(ExcelErrorKind::Num),
        Some(n) => LiteralValue::Number(n.floor()),
        None => v.clone(),
    }
}

/// The first day on which Excel's 1900 date system and the calendar agree, 1 March 1900.
const FIRST_COMMON: f64 = 61.0;

/// Whole weeks that lead from any earlier day past [`FIRST_COMMON`].
const WEEKS_ON: f64 = 70.0;

/// The day of a serial. A time is read to the second, and from half a second before midnight on it is
/// the next day.
fn day_of(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    const SECONDS: f64 = 86_400.0;
    let v = match v {
        LiteralValue::Boolean(b) => LiteralValue::Number(f64::from(u8::from(*b))),
        other => to_number(other, dates, false),
    };
    match number_of(&v) {
        Some(n) if n >= 0.0 => {
            // Half a second is one as well when the last bit of the day hides it.
            let last_bit = n * f64::EPSILON * SECONDS;
            let is_next = (n.fract() * SECONDS + last_bit).round() >= SECONDS;
            LiteralValue::Number(n.floor() + f64::from(u8::from(is_next)))
        }
        _ => v,
    }
}

/// For `ROUND` and its kind over places that stand in a cell: what to multiply by first (`is_scale`),
/// and the places that are left then ([`corrected_call`]).
fn places(v: &LiteralValue, dates: DateSystem, is_scale: bool) -> LiteralValue {
    let n = match v {
        LiteralValue::Boolean(b) => Some(f64::from(u8::from(*b))),
        other => {
            let n = to_number(other, dates, false);
            if matches!(n, LiteralValue::Error(_)) {
                return n;
            }
            number_of(&n).map(f64::trunc)
        }
    };
    let n = n.unwrap_or(0.0);
    LiteralValue::Number(match (SHIFTED.contains(&n), is_scale) {
        (true, true) => 10f64.powi(n as i32),
        (true, false) => 0.0,
        (false, true) => 1.0,
        // More change nothing, and the engine has no such power of ten.
        (false, false) => n.clamp(-300.0, 300.0),
    })
}

/// How many places `ROUND` is given as a shift.
const SHIFTED: std::ops::RangeInclusive<f64> = 1.0..=15.0;

/// Whether a day comes before [`FIRST_COMMON`], where its day of the week is one of Excel's own.
fn early(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match v {
        LiteralValue::Error(_) => v.clone(),
        _ => LiteralValue::Boolean(is_early(number_of(v), dates)),
    }
}

fn is_early(day: Option<f64>, dates: DateSystem) -> bool {
    dates == DateSystem::Excel1900 && day.is_some_and(|n| n < FIRST_COMMON)
}

/// `DATED(year, month, day, the first of the month)` for `DATE`. Excel counts the days on from the
/// first of the month, past a 29 February 1900 that the calendar has not.
fn dated(given: &[Given], dates: DateSystem) -> LiteralValue {
    const MOST: f64 = i16::MAX as f64;
    let [Given::One(year), Given::One(month), Given::One(day), Given::One(first)] = given else {
        return unanswered("a part of several dates at once");
    };
    let (Some(year), Some(month), Some(day)) = (number_of(year), number_of(month), number_of(day))
    else {
        let is_error = |v: &&LiteralValue| matches!(v, LiteralValue::Error(_));
        return [year, month, day].into_iter().find(is_error).unwrap_or(first).clone();
    };
    if year < 0.0 {
        return unanswered("a year below 0");
    }
    if year >= 10_000.0 || month.abs() > MOST {
        return error(ExcelErrorKind::Num);
    }
    let least = if dates == DateSystem::Excel1900 { 1.0 } else { 0.0 };
    let is_there = |n: &f64| *n >= least && is_day(*n, dates);
    match number_of(first).filter(is_there) {
        Some(first) => {
            let day = if day.abs() > MOST { MOST } else { day };
            serial(&LiteralValue::Number(first + day - 1.0), dates)
        }
        None => error(ExcelErrorKind::Num),
    }
}

/// 1 for the 29 February 1900, and 0 for every other day.
fn leap_day(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    let is_it = dates == DateSystem::Excel1900
        && number_of(v).is_some_and(|n| n.floor() == FIRST_COMMON - 1.0);
    match v {
        LiteralValue::Error(_) => v.clone(),
        _ => LiteralValue::Number(f64::from(u8::from(is_it))),
    }
}

/// `MONTHS_ON(day, months, the engine's answer)` for `EDATE`.
fn months_on(given: &[Given], dates: DateSystem) -> LiteralValue {
    let [Given::One(day), Given::One(months), Given::One(answer)] = given else {
        return unanswered("a part of several dates at once");
    };
    if dates == DateSystem::Excel1904 {
        return answer.clone();
    }
    let whole = |v| number_of(v).map(f64::trunc);
    match (whole(day), whole(months), number_of(answer)) {
        // The engine says 0 for every day before the first.
        (Some(day), Some(months), Some(0.0)) if (day, months) != (0.0, 0.0) => {
            error(ExcelErrorKind::Num)
        }
        // Two months after 0 January is 0 March.
        (Some(0.0), _, Some(59.0)) => LiteralValue::Number(60.0),
        _ => answer.clone(),
    }
}

fn date_value(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match v {
        LiteralValue::Error(_) => v.clone(),
        // A date is written with signs: `5` and `5%` are numbers and no dates.
        LiteralValue::Text(t) if t.trim_matches(' ').matches('-').count() == 2 => {
            to_number(v, dates, false)
        }
        LiteralValue::Text(t) if read(t, dates) == Reading::Unsure => to_number(v, dates, false),
        _ => error(ExcelErrorKind::Value),
    }
}

/// `VALUE`: a number is one, a truth value is none.
fn value_of(v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match v {
        LiteralValue::Boolean(_) => error(ExcelErrorKind::Value),
        other => to_number(other, dates, false),
    }
}

/// `SAID(the number in the format, the value)` for `TEXT`: a truth value and a text without a number
/// in it are written as they are.
fn shown(said: &LiteralValue, v: &LiteralValue, dates: DateSystem) -> LiteralValue {
    match v {
        LiteralValue::Boolean(_) => LiteralValue::Text(written(v)),
        LiteralValue::Error(_) => v.clone(),
        LiteralValue::Text(t) if read(t, dates) == Reading::No => v.clone(),
        _ => said.clone(),
    }
}

/// `FIND` and `SEARCH` (`is_pattern`): what, in which text, and from where on. They count the units of
/// UTF-16. `FIND` finds nothing at the end of a text as well, and `SEARCH` before a character only.
fn find_text(given: &[Given], is_pattern: bool) -> LiteralValue {
    let [Given::One(what), Given::One(within), Given::One(from)] = given else {
        return unanswered("a search in several texts at once");
    };
    if let Some(error) = error_of(what, within).or_else(|| error_of(from, from)) {
        return error;
    }
    let (what, within) = (written(what), written(within));
    let from = number_of(from).unwrap_or(0.0);
    if from < 1.0 || is_pattern && what.encode_utf16().count() > LONGEST {
        return error(ExcelErrorKind::Value);
    }
    let from = from as usize - 1;
    let place = if is_pattern {
        Pattern::read(&what).find(&pattern::units(&within), from)
    } else {
        let what: Vec<u16> = what.encode_utf16().collect();
        let within: Vec<u16> = within.encode_utf16().collect();
        (from..=within.len()).find(|at| within[*at..].starts_with(&what))
    };
    place.map_or_else(|| error(ExcelErrorKind::Value), |at| LiteralValue::Number(at as f64 + 1.0))
}

/// `UPPER` (`is_upper`) or `LOWER`, letter by letter. The engine knows those of ASCII only.
fn in_letters(v: &LiteralValue, is_upper: bool) -> LiteralValue {
    let text = match v {
        LiteralValue::Text(text) => text,
        LiteralValue::Empty => return LiteralValue::Text(String::new()),
        other => return other.clone(),
    };
    if text.is_ascii() {
        let text = if is_upper { text.to_ascii_uppercase() } else { text.to_ascii_lowercase() };
        return LiteralValue::Text(text);
    }
    /// A letter whose other one is a single one too.
    fn single(mut other: impl Iterator<Item = char>, c: char) -> char {
        match (other.next(), other.next()) {
            (Some(o), None) => o,
            _ => c,
        }
    }
    let mut said = String::with_capacity(text.len());
    let mut rest = text.chars().peekable();
    while let Some(c) = rest.next() {
        let is_end = !rest.peek().is_some_and(|next| next.is_alphanumeric());
        said.push(match c {
            // Letters Excel's tables are too old for, or that it leaves as they are.
            'ſ' | 'ƛ' | 'ȿ' | 'ɀ' | '\u{345}' | '\u{514}'..='\u{52f}' => c,
            '\u{250}'..='\u{36f}' if single(c.to_uppercase(), c) != c => {
                return unanswered("capitals of rare letters")
            }
            'ẛ' | 'ẞ' | '\u{1efa}'..='\u{1eff}' => c,
            // A Greek capital has no accent.
            'ά' if is_upper => 'Α',
            'έ' if is_upper => 'Ε',
            'ή' if is_upper => 'Η',
            'ί' if is_upper => 'Ι',
            'ό' if is_upper => 'Ο',
            'ύ' if is_upper => 'Υ',
            'ώ' if is_upper => 'Ω',
            'ΐ' if is_upper => 'Ϊ',
            'ΰ' if is_upper => 'Ϋ',
            'µ' if is_upper => c,
            'İ' if !is_upper => 'i',
            'Σ' if !is_upper => {
                if is_end {
                    'ς'
                } else {
                    'σ'
                }
            }
            '\0'..='\u{58f}' | '\u{1e00}'..='\u{1eff}' | 'Ⓐ'..='ⓩ' | 'Ａ'..='ｚ' => {
                if is_upper {
                    single(c.to_uppercase(), c)
                } else {
                    single(c.to_lowercase(), c)
                }
            }
            _ => c,
        });
    }
    LiteralValue::Text(said)
}

/// `PROPER`: a letter after anything but a letter is a capital, and every other one is not.
fn in_words(v: &LiteralValue) -> LiteralValue {
    let LiteralValue::Text(text) = v else {
        return in_letters(v, true);
    };
    let (mut said, mut is_inside) = (String::with_capacity(text.len()), false);
    for c in text.chars() {
        match in_letters(&LiteralValue::Text(c.to_string()), !is_inside) {
            LiteralValue::Text(one) => said.push_str(&one),
            other => return other,
        }
        is_inside = c.is_alphabetic();
    }
    LiteralValue::Text(said)
}

/// `TRIM` takes spaces away and no other blank.
fn trim(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Text(t) => {
            LiteralValue::Text(t.split(' ').filter(|w| !w.is_empty()).collect::<Vec<_>>().join(" "))
        }
        LiteralValue::Empty => LiteralValue::Text(String::new()),
        other => other.clone(),
    }
}

/// A text with a character for each of its UTF-16 units: Excel counts those, and the engine the
/// characters. For `LEN` and `MID` only; the units stand for themselves in no other place.
fn units(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Text(t) if t.chars().any(|c| c.len_utf16() > 1) => {
            let unit = |u: u16| match u {
                0xD800..=0xDFFF => char::from_u32(0xF0000 + u32::from(u)),
                u => char::from_u32(u32::from(u)),
            };
            LiteralValue::Text(t.encode_utf16().filter_map(unit).collect())
        }
        other => other.clone(),
    }
}

/// A piece of such a text as a text again. Half a character is one only to Excel.
fn characters(v: &LiteralValue) -> LiteralValue {
    let is_unit = |c: &char| (0xFD800..=0xFDFFF).contains(&u32::from(*c));
    match v {
        LiteralValue::Text(t) if t.chars().any(|c| is_unit(&c)) => {
            let mut units = Vec::with_capacity(t.len());
            for c in t.chars() {
                if is_unit(&c) {
                    units.push((u32::from(c) - 0xF0000) as u16);
                } else {
                    units.extend_from_slice(c.encode_utf16(&mut [0; 2]));
                }
            }
            String::from_utf16(&units).map_or_else(
                |_| unanswered("a piece of a text that ends inside a character"),
                LiteralValue::Text,
            )
        }
        other => other.clone(),
    }
}

pub fn error(kind: ExcelErrorKind) -> LiteralValue {
    LiteralValue::Error(ExcelError::new(kind))
}

/// The texts `TRUE` and `FALSE` are truth values where one is asked for.
pub fn to_logical(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Text(t) if t.eq_ignore_ascii_case("TRUE") => LiteralValue::Boolean(true),
        LiteralValue::Text(t) if t.eq_ignore_ascii_case("FALSE") => LiteralValue::Boolean(false),
        other => other.clone(),
    }
}

/// `AND` (`all`) or `OR` over every argument. Texts and empty cells do not count, except the text
/// `TRUE` or `FALSE` given as a value; an error anywhere is the answer.
fn all_or_any(given: &[Given], all: bool) -> LiteralValue {
    let mut found: Option<bool> = None;
    let mut read = |v: &LiteralValue, by_value: bool| {
        let v = if by_value { to_logical(v) } else { v.clone() };
        let one = match &v {
            LiteralValue::Error(_) => return Some(v),
            LiteralValue::Boolean(b) => *b,
            other => match number_of(other) {
                Some(n) => n != 0.0,
                None => return None,
            },
        };
        found = Some(found.map_or(one, |so_far| if all { so_far && one } else { so_far || one }));
        None
    };
    for arg in given {
        let failed = match arg {
            Given::Omitted => read(&LiteralValue::Number(0.0), true),
            Given::One(v) => read(v, true),
            Given::List(list) => list.values.iter().find_map(|v| read(v, false)),
            Given::Cells(cells) => cells.filled().find_map(|(_, _, v)| read(v, false)),
        };
        if let Some(error) = failed {
            return error;
        }
    }
    found.map_or_else(
        || LiteralValue::Error(ExcelError::new(ExcelErrorKind::Value)),
        LiteralValue::Boolean,
    )
}

/// `XOR`: whether an odd number of its arguments is true. It reads them as `AND` does.
fn odd_truths(given: &[Given]) -> LiteralValue {
    let mut found: Option<bool> = None;
    for one in given {
        let each: Vec<Given> = match one {
            Given::List(list) => list.values.iter().map(one_cell).collect(),
            Given::Cells(cells) => cells.filled().map(|(_, _, v)| one_cell(v)).collect(),
            other => vec![other.clone()],
        };
        for v in each {
            match all_or_any(&[v], true) {
                LiteralValue::Boolean(b) => found = Some(found.is_some_and(|so_far| so_far) != b),
                // Nothing that is true or false.
                LiteralValue::Error(e) if e.kind == ExcelErrorKind::Value => {}
                other => return other,
            }
        }
    }
    found.map_or_else(|| error(ExcelErrorKind::Value), LiteralValue::Boolean)
}

/// A value that is passed over where it is a text, as one in a cell is.
fn one_cell(v: &LiteralValue) -> Given {
    Given::List(List { rows: 1, columns: 1, values: vec![v.clone()] })
}

/// What `SUM`, `MIN` or `LARGE` reads of computed values. Of several it is the numbers, an empty cell
/// being 0; one alone counts as what it is, and a text as the number in it. `COUNT` passes over an
/// error and a text without one (`is_count`), and the others hand both on.
fn numbers_of(given: Given, dates: DateSystem, is_count: bool) -> Given {
    if !matches!(given, Given::List(_) | Given::Cells(_)) {
        return given.map(|v| match v {
            LiteralValue::Text(t) if is_count && read(t, dates) == Reading::No => v.clone(),
            LiteralValue::Text(_) => to_number(v, dates, false),
            LiteralValue::Error(_) if is_count => LiteralValue::Text(String::new()),
            other => filled(other),
        });
    }
    let (rows, columns) = given.size();
    let mut numbers = given.spread(rows, columns);
    numbers.retain(|v| match v {
        LiteralValue::Boolean(_) | LiteralValue::Text(_) => false,
        LiteralValue::Error(_) => !is_count,
        _ => true,
    });
    for v in numbers.iter_mut().filter(|v| **v == LiteralValue::Empty) {
        *v = LiteralValue::Number(0.0);
    }
    // A list has to hold something, and a text is passed over; one alone would be a value.
    numbers.resize(numbers.len().max(1) + 1, LiteralValue::Text(String::new()));
    Given::List(List { rows: numbers.len(), columns: 1, values: numbers })
}

/// One value as a list of one, which is what `ROW()` makes of it: `SUM(ROW()>3)` is 0 in every row,
/// because `SUM` passes over a truth value and a text in a list.
fn listed(given: Given) -> Given {
    let (rows, columns) = given.size();
    let values = given.spread(rows, columns).iter().map(filled).collect();
    Given::List(List { rows, columns, values })
}

/// A value of which only the branch taken says whether it is a list of one: no matter for a number,
/// nor for a truth value that `AND` or `OR` asks for (`is_truth`).
fn either(given: Given, is_truth: bool) -> Given {
    let is_same = match &given {
        Given::One(LiteralValue::Text(_) | LiteralValue::Empty) => false,
        Given::One(LiteralValue::Boolean(_)) => is_truth,
        Given::Omitted | Given::One(_) => true,
        // Both a list and a cell pass over a text.
        several => {
            let (rows, columns) = several.size();
            let is_empty = |i, j| several.at(i, j) == Some(&LiteralValue::Empty);
            !(0..rows).any(|i| (0..columns).any(|j| is_empty(i, j)))
        }
    };
    match given {
        _ if !is_same => {
            Given::One(unanswered("a choice between ROW() or COLUMN() and another value"))
        }
        several @ (Given::List(_) | Given::Cells(_)) => listed(several),
        one => one,
    }
}

/// `DATEPART(which, serial, the engine's answer)`: the days Excel has and the calendar has not.
fn date_part(given: &[Given], dates: DateSystem) -> LiteralValue {
    let [Given::One(which), Given::One(serial), Given::One(answer)] = given else {
        return unanswered("a part of several dates at once");
    };
    let part = match which {
        LiteralValue::Text(t) => t.as_str(),
        _ => "",
    };
    let day = number_of(serial).map(f64::floor);
    let said = number_of(answer);
    let fixed = match (part, day) {
        // Where there is no such month, the engine says 0.
        ("EOMONTH", Some(_)) if said.is_some_and(|n| n < 1.0) => {
            return match dates {
                DateSystem::Excel1900 => error(ExcelErrorKind::Num),
                DateSystem::Excel1904 => any_day(&LiteralValue::Number(-1.0), dates),
            }
        }
        _ if dates == DateSystem::Excel1904 => return answer.clone(),
        ("DAY", Some(0.0)) => 0.0,
        ("MONTH", Some(0.0)) => 1.0,
        ("YEAR", Some(0.0)) => 1900.0,
        ("DAY", Some(60.0)) => 29.0,
        // 1 January is a Sunday there, and the last day of the year before it is in week 52.
        ("WEEKNUM 1", Some(from)) if from < FIRST_COMMON => ((from + 6.0) / 7.0).floor(),
        ("WEEKNUM 2", Some(from)) if from < FIRST_COMMON => ((from + 12.0) / 7.0).floor(),
        ("WEEKNUM 21", Some(0.0 | 1.0)) => 52.0,
        ("WEEKNUM 21", Some(from)) if from < FIRST_COMMON => ((from + 5.0) / 7.0).floor(),
        ("WORKDAY", Some(_)) if is_early(said, dates) => {
            return unanswered("a working day of early 1900")
        }
        _ => return answer.clone(),
    };
    LiteralValue::Number(fixed)
}

// -- the rewriting ------------------------------------------------------------------------------

/// `tree`, a rule's whole formula, with the places that differ calling the functions above.
/// `text` is the formula as it is written, and says what the tree does not: whether one pair of
/// parentheses holds all of it.
pub fn correct(tree: &ASTNode, text: &str) -> ASTNode {
    let tree = corrected(tree);
    match &tree.node_type {
        ASTNodeType::BinaryOp { op, left, .. }
            if (op == "+" || op == "-") && !is_in_parentheses(text) =>
        {
            call("RENDLIO.LAST_ADDED", vec![left.as_ref().clone(), tree.clone()])
        }
        _ => tree,
    }
}

pub fn is_in_parentheses(text: &str) -> bool {
    let text = text.strip_prefix('=').unwrap_or(text).trim();
    let (mut depth, mut quote) = (0, None);
    for (at, c) in text.char_indices() {
        match (quote, c) {
            (Some(q), _) if c == q => quote = None,
            (Some(_), _) => {}
            (None, '"' | '\'') => quote = Some(c),
            (None, '(') => depth += 1,
            (None, ')') => depth -= 1,
            _ => {}
        }
        if depth == 0 {
            return at > 0 && at + 1 == text.len();
        }
    }
    false
}

fn corrected(tree: &ASTNode) -> ASTNode {
    let node = map_children(tree, &mut corrected);
    match node.node_type {
        ASTNodeType::BinaryOp { op, left, right } => {
            let name = match op.as_str() {
                "=" => "RENDLIO.EQ",
                "<>" => "RENDLIO.NE",
                "<" => "RENDLIO.LT",
                "<=" => "RENDLIO.LE",
                ">" => "RENDLIO.GT",
                ">=" => "RENDLIO.GE",
                "&" => "RENDLIO.JOIN",
                "+" | "-" | "*" | "/" | "^" => {
                    let (left, right) = (operand_of(*left), operand_of(*right));
                    if op == "^" && !whole(&right).is_some_and(|n| n > 0) {
                        return call(&format!("{LATER}^"), vec![left, right]);
                    }
                    return operator(&op, left, right);
                }
                _ => return ASTNode::new(ASTNodeType::BinaryOp { op, left, right }, None),
            };
            call(name, vec![*left, *right])
        }
        ASTNodeType::UnaryOp { op, expr } if op == "-" || op == "%" => {
            let expr = Box::new(operand_of(*expr));
            ASTNode::new(ASTNodeType::UnaryOp { op, expr }, None)
        }
        ASTNodeType::Function { name, args } => corrected_call(&plain_name(&name), args),
        ASTNodeType::Literal(LiteralValue::Number(n)) => literal(LiteralValue::Number(typed(n))),
        _ => node,
    }
}

/// One side of an operator that counts, read where it can be a text.
fn operand_of(node: ASTNode) -> ASTNode {
    let is_number = match &node.node_type {
        ASTNodeType::Literal(v) => !matches!(v, LiteralValue::Text(_)),
        ASTNodeType::BinaryOp { op, .. } => op != "&",
        ASTNodeType::UnaryOp { op, .. } => op == "-" || op == "%",
        ASTNodeType::Function { name, .. } => matches!(
            name.strip_prefix(LATER).unwrap_or(name),
            "ROW"
                | "COLUMN"
                | "ROWS"
                | "COLUMNS"
                | "TODAY"
                | "NOW"
                | "SUM"
                | "MIN"
                | "MAX"
                | "COUNT"
                | "COUNTA"
                | "COUNTIF"
                | "COUNTIFS"
                | "SUMIF"
                | "SUMIFS"
                | "AVERAGE"
                | "SUMPRODUCT"
                | "MATCH"
                | "ABS"
                | "INT"
                | "ROUND"
                | "MOD"
                | "LEN"
                | "WEEKDAY"
                | "DAY"
                | "MONTH"
                | "YEAR"
                | "DATE"
                | "EDATE"
                | "EOMONTH"
                | "WORKDAY"
                | "NETWORKDAYS"
                | "WEEKNUM"
                | "^"
                | "RENDLIO.FIND"
                | "RENDLIO.SEARCH"
                | "RENDLIO.OPERAND"
                | "RENDLIO.EQ"
                | "RENDLIO.NE"
                | "RENDLIO.LT"
                | "RENDLIO.LE"
                | "RENDLIO.GT"
                | "RENDLIO.GE"
        ),
        _ => false,
    };
    if is_number {
        node
    } else {
        call("RENDLIO.OPERAND", vec![node])
    }
}

fn corrected_call(name: &str, args: Vec<ASTNode>) -> ASTNode {
    match name {
        // They read one argument twice, and so it has to be a value first: a call within a call within a
        // call would be twice as large with every level.
        "FIXED" | "SMALL" => call(&format!("{LATER}{name}"), args),
        _ => corrected_now(name, args),
    }
}

fn corrected_now(name: &str, mut args: Vec<ASTNode>) -> ASTNode {
    match (name, args.as_slice()) {
        ("AND" | "OR", _) => {
            let args = args.into_iter().map(|arg| as_listed(arg, "RENDLIO.EITHER_TRUTH"));
            return call(&format!("{PREFIX}{name}"), args.collect());
        }
        ("NOT" | "IF", [first, ..]) => args[0] = call("RENDLIO.LOGICAL", vec![first.clone()]),
        ("ROUND" | "ROUNDUP" | "ROUNDDOWN" | "TRUNC", [_, _]) => {
            return call(&format!("{LATER}{name}"), args);
        }
        (
            "SUM" | "MIN" | "MAX" | "AVERAGE" | "COUNT" | "MEDIAN" | "PRODUCT" | "SUMSQ" | "STDEV"
            | "STDEV.S" | "STDEVP" | "STDEV.P" | "VAR" | "VAR.S" | "VARP" | "VAR.P" | "AVEDEV"
            | "DEVSQ" | "GEOMEAN" | "HARMEAN" | "MODE" | "MODE.SNGL",
            _,
        ) => {
            let read = if name == "COUNT" { "RENDLIO.COUNTED" } else { "RENDLIO.NUMBERS" };
            return call(
                name,
                args.into_iter().map(|arg| numbers(read, as_listed(arg, EITHER))).collect(),
            );
        }
        // A computed nothing is a value: `COUNTA(IFERROR(A1,0))` is 1 for an empty A1.
        ("COUNTA", _) => {
            let given = |arg| numbers("RENDLIO.GIVEN", as_listed(arg, EITHER));
            return call(name, args.into_iter().map(given).collect());
        }
        ("XOR", _) => return call("RENDLIO.XOR", args),
        ("FIXED", [value, rest @ ..]) => {
            let two = || literal(LiteralValue::Number(2.0));
            let places = rest.first().cloned().unwrap_or_else(two);
            args[0] = corrected_call("ROUND", vec![value.clone(), places]);
        }
        ("POWER", [_, _]) => return corrected(&operator_of("^", args)),
        ("RANK.EQ", _) => return corrected_call("RANK", args),
        ("ISOWEEKNUM", [day]) => {
            let monday = literal(LiteralValue::Number(21.0));
            return corrected_call("WEEKNUM", vec![day.clone(), monday]);
        }
        (
            "PERCENTILE" | "PERCENTILE.INC" | "PERCENTILE.EXC" | "QUARTILE" | "QUARTILE.INC"
            | "QUARTILE.EXC",
            [values, place],
        ) => {
            let values = numbers("RENDLIO.NUMBERS", as_listed(values.clone(), EITHER));
            return call(name, vec![values, call("RENDLIO.VALUE", vec![place.clone()])]);
        }
        ("LARGE" | "SMALL", [values, place]) => {
            let place = call("RENDLIO.VALUE", vec![place.clone()]);
            let place = if name == "LARGE" {
                call("RENDLIO.LARGEST", vec![place])
            } else {
                let count = corrected_call("COUNT", vec![values.clone()]);
                call("RENDLIO.SMALLEST", vec![place, count])
            };
            let values = numbers("RENDLIO.NUMBERS", as_listed(values.clone(), EITHER));
            return call(name, vec![values, place]);
        }
        ("WEEKDAY", [day, ..]) => {
            let day = call("RENDLIO.DAY_OF", vec![day.clone()]);
            args[0] = call("RENDLIO.SERIAL", vec![day]);
        }
        ("UPPER" | "LOWER" | "PROPER", [value]) => {
            return call(&format!("{PREFIX}{name}"), vec![to_texts(value.clone())]);
        }
        ("ISEVEN" | "ISODD", [value]) => args[0] = call("RENDLIO.PARITY", vec![value.clone()]),
        ("VALUE", [value]) => return call("RENDLIO.VALUE_OF", vec![value.clone()]),
        ("DATEVALUE", [value]) => return call("RENDLIO.DATEVALUE", vec![value.clone()]),
        ("TRIM", [value]) => return call("RENDLIO.TRIM", vec![to_texts(value.clone())]),
        ("LEN", [value]) => {
            return call(name, vec![call("RENDLIO.UNITS", vec![to_texts(value.clone())])]);
        }
        // `MID` counts the units of UTF-16, and the two others characters.
        ("LEFT" | "RIGHT", [value, ..]) => {
            args[0] = to_texts(value.clone());
            for places in &mut args[1..] {
                *places = call("RENDLIO.NEAR", vec![places.clone()]);
            }
        }
        ("MID", [value, ..]) => {
            args[0] = call("RENDLIO.UNITS", vec![to_texts(value.clone())]);
            for place in &mut args[1..] {
                *place = call("RENDLIO.VALUE", vec![place.clone()]);
            }
            return call("RENDLIO.CHARACTERS", vec![call(name, args)]);
        }
        ("FIND" | "SEARCH", [what, within, from @ ..]) => {
            let from = from.first().cloned();
            let from = from.unwrap_or_else(|| literal(LiteralValue::Number(1.0)));
            let from = call("RENDLIO.NEAR", vec![from]);
            let given = vec![to_texts(what.clone()), to_texts(within.clone()), from];
            return call(&format!("{PREFIX}{name}"), given);
        }
        ("TEXT", [_, format]) => {
            if matches!(format.node_type, ASTNodeType::Literal(LiteralValue::Text(_))) {
                return call(&format!("{LATER}{name}"), args);
            }
        }
        ("DAY" | "MONTH" | "YEAR", [_])
        | ("MOD", [_, _])
        | ("DATE", [_, _, _])
        | ("EDATE" | "EOMONTH", [_, _])
        | ("WORKDAY" | "NETWORKDAYS", [_, _, ..])
        | ("WEEKNUM", [_, ..]) => return call(&format!("{LATER}{name}"), args),
        _ => {}
    }
    let args = args
        .into_iter()
        .enumerate()
        .map(|(at, arg)| match asks_for(name, at) {
            _ if matches!(arg.node_type, ASTNodeType::Omitted) => arg,
            Asks::Number => number(arg),
            Asks::Near => call("RENDLIO.NEAR", vec![arg]),
            Asks::NoTruth => no_truths(arg),
            Asks::Value if operand_is_read(&arg) => call("RENDLIO.VALUE", vec![arg]),
            Asks::Text => to_texts(arg),
            _ => arg,
        })
        .collect();
    call(name, args)
}

/// The call `name` stood for in the rule, whose arguments are values and references now.
pub fn expand(name: &str, mut args: Vec<ASTNode>) -> ASTNode {
    let zero = || literal(LiteralValue::Number(0.0));
    let is_early = |day: &ASTNode| call("RENDLIO.EARLY", vec![day.clone()]);
    // As many days further, on the same day of the week, Excel's days and the calendar's agree.
    let weeks = || literal(LiteralValue::Number(WEEKS_ON));
    match (name, args.as_slice()) {
        ("FIXED" | "SMALL", _) => corrected_now(name, args),
        // Excel cuts the shifted number at 15 digits: ROUND(1.005,2) is 1.01.
        ("ROUND" | "ROUNDUP" | "ROUNDDOWN" | "TRUNC", [value, places]) => {
            let places = match name {
                "ROUND" => call("RENDLIO.NEAR", vec![places.clone()]),
                _ => places.clone(),
            };
            let scale = call("RENDLIO.SCALE", vec![places.clone()]);
            let shifted = operator("*", operand_of(value.clone()), scale.clone());
            let left = call("RENDLIO.PLACES", vec![places.clone()]);
            operator("/", call(name, vec![number(shifted), left]), scale)
        }
        ("^", [left, right]) => {
            let left = call("RENDLIO.BASE", vec![left.clone(), right.clone()]);
            operator("^", left, right.clone())
        }
        ("MOD", [number, by]) => {
            let [number, by] = [number, by].map(|n| call("RENDLIO.VALUE", vec![n.clone()]));
            call(name, vec![call("RENDLIO.DIVIDED", vec![number, by.clone()]), by])
        }
        ("DAY" | "MONTH" | "YEAR", [serial]) => {
            let day = call("RENDLIO.DAY_OF", vec![serial.clone()]);
            date(name, call("RENDLIO.SERIAL", vec![day]))
        }
        ("DATE", [year, month, day]) => {
            let near = |n: &ASTNode| call("RENDLIO.NEAR", vec![n.clone()]);
            let mut given = [year, month, day].map(near).to_vec();
            let first = literal(LiteralValue::Number(1.0));
            given.push(call(name, vec![given[0].clone(), given[1].clone(), first]));
            call("RENDLIO.DATED", given)
        }
        ("EDATE" | "EOMONTH", [day, months]) => {
            let day = a_day(day.clone());
            let mut from = day.clone();
            if name == "EOMONTH" {
                // Day 0 belongs to January 1900, and the engine puts it in the year before.
                let is_first = call("RENDLIO.EQ", vec![call("INT", vec![day.clone()]), zero()]);
                from = operator("+", from, is_first);
            }
            let months = no_truths(months.clone());
            if name == "EOMONTH" {
                let answer = part(name, day, call(name, vec![from, months]));
                return call("RENDLIO.ANY_DAY", vec![answer]);
            }
            // The 29 February 1900 is one month after 29 January, and the calendar has no such day.
            let is_leap = || call("RENDLIO.LEAP_DAY", vec![day.clone()]);
            let january = operator("*", is_leap(), literal(LiteralValue::Number(31.0)));
            let from = operator("-", from, january);
            let answer = call(name, vec![from, operator("+", months.clone(), is_leap())]);
            call("RENDLIO.ANY_DAY", vec![call("RENDLIO.MONTHS_ON", vec![day, months, answer])])
        }
        ("WORKDAY", [from, days, ..]) => {
            let (from, days) = (a_day(from.clone()), no_truths(days.clone()));
            let shifted = call(name, vec![operator("+", from.clone(), weeks()), days.clone()]);
            args[0] = from.clone();
            args[1] = days;
            let answer = call(
                "IF",
                vec![
                    is_early(&from),
                    operator("-", shifted, weeks()),
                    part(name, from, call(name, args)),
                ],
            );
            call("RENDLIO.ANY_DAY", vec![answer])
        }
        ("NETWORKDAYS", [from, to, ..]) => {
            let (from, to) = (a_day(from.clone()), a_day(to.clone()));
            let first = || literal(LiteralValue::Number(FIRST_COMMON));
            let on = |day: &ASTNode| operator("+", day.clone(), weeks());
            let last = || literal(LiteralValue::Number(FIRST_COMMON - 1.0 + WEEKS_ON));
            let with = |from: ASTNode, to: ASTNode| {
                let mut all = args.clone();
                all[0] = from;
                all[1] = to;
                call(name, all)
            };
            let without = |from: ASTNode, to: ASTNode| call(name, vec![from, to]);
            let from_early = call(
                "IF",
                vec![
                    is_early(&to),
                    without(on(&from), on(&to)),
                    operator("+", without(on(&from), last()), with(first(), to.clone())),
                ],
            );
            // Backwards the days are counted below 0, and the two parts forwards.
            let back = operator("-", zero(), without(on(&to), last()));
            let back = operator("-", back, with(first(), from.clone()));
            let from_common = call("IF", vec![is_early(&to), back, with(from.clone(), to.clone())]);
            call("IF", vec![is_early(&from), from_early, from_common])
        }
        ("WEEKNUM", [day, ..]) => {
            let day = a_day(day.clone());
            args[0] = day.clone();
            let kind = args.get(1).map_or(Some(1), whole);
            part(&format!("WEEKNUM {}", kind.unwrap_or_default()), day, call(name, args))
        }
        ("TEXT", [value, format]) => match &format.node_type {
            ASTNodeType::Literal(LiteralValue::Text(format)) => text(value, format),
            _ => call(name, args),
        },
        _ => call(name, args),
    }
}

enum Asks {
    Anything,
    /// A number that is cut to a whole one, a digit or a day.
    Number,
    /// A whole number, [`near`] it.
    Near,
    /// A number as it is.
    Value,
    /// The same, and a truth value is none.
    NoTruth,
    Text,
}

fn asks_for(name: &str, at: usize) -> Asks {
    match (name, at) {
        ("INT" | "TRUNC", 0) => Asks::Number,
        ("ABS" | "RANK", 0) => Asks::Value,
        ("WEEKDAY", 1) => Asks::Near,
        ("EXACT", 0 | 1) | ("SUBSTITUTE", 0..=2) | ("CONCATENATE", _) => Asks::Text,
        ("SUBSTITUTE", 3) => Asks::NoTruth,
        ("REPLACE", 0 | 3) | ("REPT" | "CODE" | "CLEAN" | "UNICODE", 0) => Asks::Text,
        ("REPLACE", 1 | 2) | ("REPT", 1) | ("CHAR" | "UNICHAR" | "ROMAN", 0) => Asks::Value,
        (
            "SQRT" | "EXP" | "LN" | "LOG" | "LOG10" | "SIGN" | "FACT" | "COMBIN" | "PERMUT"
            | "CEILING" | "FLOOR" | "EVEN" | "ODD" | "SIN" | "COS" | "TAN" | "ASIN" | "ACOS"
            | "ATAN" | "ATAN2" | "SINH" | "COSH" | "TANH" | "DEGREES" | "RADIANS" | "TIME" | "HOUR"
            | "MINUTE" | "SECOND" | "DAYS" | "PMT" | "PV" | "FV" | "NPER" | "RATE" | "IPMT"
            | "PPMT" | "SLN" | "SYD" | "DB" | "DDB",
            _,
        )
        | ("FIXED", 1)
        | ("CEILING.MATH" | "FLOOR.MATH", _)
        | ("XLOOKUP", 4 | 5)
        | ("XMATCH", 2 | 3)
        | ("RANK.AVG", 0)
        | ("DAYS360", 0 | 1)
        | ("DATEDIF", 0 | 1)
        | ("NPV", 0)
        | ("YEARFRAC", 2)
        | ("IRR", 1) => Asks::Value,
        (
            "MROUND" | "QUOTIENT" | "GCD" | "LCM" | "EFFECT" | "NOMINAL" | "CUMIPMT" | "CUMPRINC"
            | "YEARFRAC",
            _,
        ) => Asks::NoTruth,
        _ => Asks::Anything,
    }
}

/// Whether `arg` can be a text, which has to be read.
fn operand_is_read(arg: &ASTNode) -> bool {
    match &arg.node_type {
        ASTNodeType::Literal(v) => matches!(v, LiteralValue::Text(_)),
        _ => true,
    }
}

/// `TEXT` with the formats the engine gets wrong, said with functions it gets right.
fn text(value: &ASTNode, format: &str) -> ASTNode {
    const DAYS: [&str; 7] =
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    const MONTHS: [&str; 12] = [
        "January",
        "February",
        "March",
        "April",
        "May",
        "June",
        "July",
        "August",
        "September",
        "October",
        "November",
        "December",
    ];
    let word = |t: &str| literal(LiteralValue::Text(t.to_string()));
    let pick = |which: ASTNode, names: &[&str], short: bool| {
        let names = names.iter().map(|n| word(if short { &n[..3] } else { n }));
        call("CHOOSE", core::iter::once(which).chain(names).collect())
    };
    let day = || call("RENDLIO.ANY_DAY", vec![call("RENDLIO.DAY_OF", vec![value.clone()])]);
    let weekday = || call("WEEKDAY", vec![day()]);
    let part = |name| date(name, day());
    // The engine rounds a half to the even digit, and writes a minus before nothing.
    let rounded = |places: i64| {
        let places = literal(LiteralValue::Int(places));
        let number = corrected_call("ROUND", vec![value.clone(), places]);
        operator("+", number, literal(LiteralValue::Number(0.0)))
    };
    // `YYYY` is `yyyy`; a letter that stands for itself keeps its case.
    let is_date =
        format.chars().all(|c| !c.is_alphabetic() || "dmyhs".contains(c.to_ascii_lowercase()));
    let is_amount = !format.chars().any(char::is_alphabetic);
    let format = if is_date { format.to_ascii_lowercase() } else { format.to_string() };
    let said = match format.as_str() {
        "ddd" => pick(weekday(), &DAYS, true),
        "dddd" => pick(weekday(), &DAYS, false),
        "mmm" => pick(part("MONTH"), &MONTHS, true),
        "mmmm" => pick(part("MONTH"), &MONTHS, false),
        "d" => to_texts(part("DAY")),
        "m" => to_texts(part("MONTH")),
        "yy" => call("RIGHT", vec![to_texts(part("YEAR")), literal(LiteralValue::Number(2.0))]),
        "0" => to_texts(rounded(0)),
        "#,##0" => call("TEXT", vec![rounded(0), word(&format)]),
        "0.00" | "#,##0.00" | "0%" => call("TEXT", vec![rounded(2), word(&format)]),
        _ if is_amount => call("TEXT", vec![number(value.clone()), word(&format)]),
        _ => call("TEXT", vec![day(), word(&format)]),
    };
    call("RENDLIO.SAID", vec![said, value.clone()])
}

/// The day, month or year of `serial`, a number.
fn date(name: &str, serial: ASTNode) -> ASTNode {
    part(name, serial.clone(), call(name, vec![serial]))
}

/// `answer`, what the engine says about `serial`, looked at by [`date_part`].
fn part(name: &str, serial: ASTNode, answer: ASTNode) -> ASTNode {
    let which = literal(LiteralValue::Text(name.to_string()));
    call("RENDLIO.DATEPART", vec![which, serial, answer])
}

/// The whole number a literal is.
fn whole(node: &ASTNode) -> Option<i32> {
    match &node.node_type {
        ASTNodeType::Literal(LiteralValue::Int(n)) => i32::try_from(*n).ok(),
        ASTNodeType::Literal(LiteralValue::Number(n)) if n.fract() == 0.0 => Some(*n as i32),
        _ => None,
    }
}

pub fn literal(v: LiteralValue) -> ASTNode {
    ASTNode::new(ASTNodeType::Literal(v), None)
}

/// Whether a computed value is a list of one because `ROW` or `COLUMN` is in it.
#[derive(Clone, Copy, PartialEq, PartialOrd)]
enum Listed {
    No,
    /// One branch of a choice is, and another is not.
    Perhaps,
    Yes,
}

fn is_listed(node: &ASTNode) -> Listed {
    let most = |nodes: &mut dyn Iterator<Item = &ASTNode>| {
        nodes.map(is_listed).fold(Listed::No, |a, b| if b > a { b } else { a })
    };
    let ASTNodeType::Function { name, args } = &node.node_type else {
        return most(&mut children(node).into_iter());
    };
    let name = name.strip_prefix(LATER).unwrap_or(name);
    match (name.strip_prefix(PREFIX).unwrap_or(name), args.as_slice()) {
        ("ROW" | "COLUMN", _) => Listed::Yes,
        // A cell stays a cell, whatever picked it, and one of several is one.
        ("INDEX" | "ONE_OF", _) => Listed::No,
        (name, args) if is_handed_back(name, 0, args.len()).is_some() => {
            let side = |is_picked: bool| {
                let of = |at: usize| is_handed_back(name, at, args.len()) == Some(is_picked);
                most(&mut args.iter().enumerate().filter(|(at, _)| of(*at)).map(|(_, arg)| arg))
            };
            match (side(false), side(true)) {
                (Listed::Yes, _) => Listed::Yes,
                (_, Listed::No) => Listed::No,
                _ => Listed::Perhaps,
            }
        }
        ("VLOOKUP" | "HLOOKUP", [_, _, others @ ..]) => most(&mut others.iter()),
        (name, args) => {
            let single = args.iter().enumerate().filter(|(at, _)| !takes_all(name, *at));
            most(&mut single.map(|(_, arg)| arg))
        }
    }
}

const EITHER: &str = "RENDLIO.EITHER";

/// An argument of a function that reads a list otherwise than a value.
fn as_listed(arg: ASTNode, either: &str) -> ASTNode {
    // A number is the same in a list and alone.
    match &arg.node_type {
        ASTNodeType::BinaryOp { .. } | ASTNodeType::UnaryOp { .. } => return arg,
        ASTNodeType::Function { name, .. } if name == "ROW" || name == "COLUMN" => return arg,
        _ => {}
    }
    match is_listed(&arg) {
        Listed::No => arg,
        Listed::Perhaps => call(either, vec![arg]),
        Listed::Yes => call("RENDLIO.LISTED", vec![arg]),
    }
}

/// Computed values as the numbers among them. A reference stays one.
fn numbers(read: &str, arg: ASTNode) -> ASTNode {
    match &arg.node_type {
        ASTNodeType::Literal(LiteralValue::Text(_)) => call(read, vec![arg]),
        ASTNodeType::Literal(LiteralValue::Error(_)) if read == "RENDLIO.COUNTED" => {
            call(read, vec![arg])
        }
        ASTNodeType::Reference { .. } | ASTNodeType::Literal(_) | ASTNodeType::Omitted => arg,
        _ => call(read, vec![arg]),
    }
}

fn number(arg: ASTNode) -> ASTNode {
    call("RENDLIO.NUMBER", vec![arg])
}

fn no_truths(arg: ASTNode) -> ASTNode {
    call("RENDLIO.NO_TRUTH", vec![arg])
}

/// A day for a function of the old add-in.
fn a_day(arg: ASTNode) -> ASTNode {
    call("RENDLIO.SERIAL", vec![no_truths(arg)])
}

/// What a function that takes a text is given.
fn to_texts(arg: ASTNode) -> ASTNode {
    match arg.node_type {
        ASTNodeType::Literal(LiteralValue::Text(_)) => arg,
        _ => call("RENDLIO.TEXT", vec![arg]),
    }
}

fn operator_of(op: &str, mut args: Vec<ASTNode>) -> ASTNode {
    let right = args.pop().expect("two sides");
    operator(op, args.pop().expect("two sides"), right)
}

fn operator(op: &str, left: ASTNode, right: ASTNode) -> ASTNode {
    let (left, right) = (Box::new(left), Box::new(right));
    ASTNode::new(ASTNodeType::BinaryOp { op: op.to_string(), left, right }, None)
}

pub fn call(name: &str, args: Vec<ASTNode>) -> ASTNode {
    ASTNode::new(ASTNodeType::Function { name: name.to_string(), args }, None)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_number_is_written_as_excel_writes_it() {
        for (n, expected) in [
            (0.0, "0"),
            (-0.0, "0"),
            (1.0 / 3.0, "0.333333333333333"),
            (2.0 / 3.0, "0.666666666666667"),
            (200.0 / 3.0, "66.6666666666667"),
            (-2.0 / 3.0, "-0.666666666666667"),
            (4.35 * 100.0, "435"),
            (0.1 * 3.0, "0.3"),
            (12.5, "12.5"),
            (1e19, "10000000000000000000"),
            (1e20, "1E+20"),
            (1e19 / 3.0, "3333333333333330000"),
            ((1.0 / 3.0) * 1e20, "33333333333333300000"),
            (1e-10, "0.0000000001"),
            (1e-17, "0.00000000000000001"),
            (1e-18, "0.000000000000000001"),
            (1e-19, "1E-19"),
            (1.25e-17, "1.25E-17"),
            (1.0 / 3.0 * 1e-6, "3.33333333333333E-07"),
            (1.23456789012345e-10, "1.23456789012345E-10"),
            (-1e20, "-1E+20"),
            (1e100, "1E+100"),
        ] {
            assert_eq!(write_number(n), expected);
        }
    }

    #[test]
    fn a_pair_of_parentheses_around_all_of_it_is_seen() {
        for text in ["($A1-$B1)", "=($A1-($B1))", " (A1&\")\") "] {
            assert!(is_in_parentheses(text), "{text}");
        }
        for text in ["$A1-$B1", "($A1)-($B1)", "", "=", "SUM(A1)", "(A1", "'(x)'!A1"] {
            assert!(!is_in_parentheses(text), "{text}");
        }
    }

    #[test]
    fn what_a_sum_leaves_is_nothing_from_fifty_binary_places_on() {
        assert!(vanishes(0.1 + 0.2, 0.1 + 0.2 - 0.3));
        assert!(vanishes(1.0, 2f64.powi(-50)) && !vanishes(1.0, 2f64.powi(-49)));
        assert!(!vanishes(0.0, 1.0) && !vanishes(1.0, 0.0));
    }

    #[test]
    fn a_number_in_a_formula_has_fifteen_digits() {
        assert_eq!(typed(12345678901234567.0), 12345678901234500.0);
        assert_eq!(typed(0.30000000000000004), 0.3);
        assert_eq!(typed(0.1234567890123456), 0.123456789012345);
        for n in [0.1, 1e300, 46385.0, 0.0, 123456789012345.0] {
            assert_eq!(typed(n), n);
        }
        assert!(has_lost_digits("$A1=1.9999999999999999"));
        for text in
            ["$A1=0.30000000000000004", "$A1=\"1.9999999999999999\"", "SUM($A$1:$A$1048576)"]
        {
            assert!(!has_lost_digits(text), "{text}");
        }
    }

    /// `COUNTIF` asked for the numbers beside the largest one there is, and never came to an end.
    #[test]
    fn the_numbers_with_the_same_digits_end_at_the_largest_one() {
        for n in [f64::MAX, f64::MIN, 1.79769313486231e308, 1e308, 0.3, -7.0, 5e-324, 0.0] {
            let (low, high) = digits_of(first_digits(n));
            assert!(low <= n && n <= high && low.is_finite() && high.is_finite(), "{n:e}");
            assert_eq!((first_digits(low), first_digits(high)), (first_digits(n), first_digits(n)));
        }
        assert_eq!(digits_of(first_digits(f64::MAX)).1, f64::MAX);
    }

    #[test]
    fn a_zero_has_no_sign() {
        let (zero, nothing) = (LiteralValue::Number(0.0), LiteralValue::Empty);
        for other in [&zero, &nothing] {
            assert_eq!(order(&LiteralValue::Number(-0.0), other, true), Some(Ordering::Equal));
        }
    }
}
