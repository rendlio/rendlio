//! Where the engine's answer is not Excel's, and the small functions that put it right.
//!
//! The engine evaluates every expression (ADR-002: Rendlio has no formula engine of its own). Some
//! of its operators and argument conversions differ from Excel's, though, and a rule whose
//! comparison differs paints other cells without a word. [`correct`] rewrites the parsed tree so
//! that those places call one of the functions below, which [`register`] adds to the engine's own
//! registry under the reserved prefix [`PREFIX`]. A rule cannot call them itself: no such name is
//! in the published profile, so FS-11 §2.7 (c) row 1 refuses it.
//!
//! Every difference was measured in Excel 16.0.20625 on 2026-12-29; `spec/fixtures/REC/
//! format-eval-rules` holds one rule for each with the cells Excel paints. In short:
//!
//! * numbers are equal when their first **15 digits** are, and `INT`, `ROUNDDOWN` or `DAY` read
//!   them that way too: `ROUNDDOWN(100*0.29,0)` is 29 and not 28;
//! * a number is less than any text and a text less than TRUE, whatever they look like; an empty
//!   cell is `0`, `""` or FALSE, as its neighbour asks;
//! * `&` writes at most 15 digits, and hands an error on;
//! * `AND` and `OR` pass over texts and empty cells, and look at every argument;
//! * the criterion of `COUNTIF` is `0` where its cell is empty, and a numeral in it counts both the
//!   numbers and the texts that show it;
//! * an empty cell that `VLOOKUP` finds is empty and not 0, and `INDEX` finds the empty cells
//!   below the last used row too;
//! * day 0 is 0 January 1900, and its week is one of Excel's own.

use std::cell::RefCell;
use std::cmp::Ordering;
use std::collections::BTreeSet;
use std::sync::{Arc, Once};

use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_eval::function::Function;
use formualizer_eval::function_registry::register_function;
use formualizer_eval::traits::{ArgumentHandle, CalcValue, FunctionContext};
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::preflight::plain_name;
use crate::reanchor::map_children;

/// The names this module adds to the engine's registry begin with this. `supported_functions`
/// leaves them out: they are not functions a workbook can call.
pub const PREFIX: &str = "RENDLIO.";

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

/// The first question these functions could not answer since the last call.
pub fn take_unanswered() -> Option<&'static str> {
    UNANSWERED.with(|u| u.borrow_mut().take())
}

fn unanswered(why: &'static str) -> LiteralValue {
    UNANSWERED.with(|u| {
        u.borrow_mut().get_or_insert(why);
    });
    LiteralValue::Error(ExcelError::new(ExcelErrorKind::Value))
}

// -- the functions ------------------------------------------------------------------------------

/// What a function is given: one value, or the cells of a reference or an array.
enum Given {
    One(LiteralValue),
    Cells(Vec<Vec<LiteralValue>>),
}

type Answer = fn(&[Given], DateSystem) -> LiteralValue;

struct Correction {
    name: &'static str,
    answer: Answer,
}

impl Function for Correction {
    fn name(&self) -> &'static str {
        self.name
    }

    fn eval<'a, 'b, 'c>(
        &self,
        args: &'c [ArgumentHandle<'a, 'b>],
        ctx: &dyn FunctionContext<'b>,
    ) -> Result<CalcValue<'b>, ExcelError> {
        let mut given = Vec::with_capacity(args.len());
        for arg in args {
            let value = arg.value()?;
            let is_range = matches!(value, CalcValue::Range(_));
            given.push(match (is_range, value.into_literal()) {
                (_, LiteralValue::Array(rows)) => Given::Cells(rows),
                (true, one) => Given::Cells(vec![vec![one]]),
                (false, one) => Given::One(one),
            });
        }
        Ok(CalcValue::Scalar((self.answer)(&given, ctx.date_system())))
    }

    fn dispatch<'a, 'b, 'c>(
        &self,
        args: &'c [ArgumentHandle<'a, 'b>],
        ctx: &dyn FunctionContext<'b>,
    ) -> Result<CalcValue<'b>, ExcelError> {
        self.eval(args, ctx)
    }
}

/// Whether an error is one Excel has, and not one of the engine's own failures.
pub fn is_excels(kind: ExcelErrorKind) -> bool {
    !matches!(kind, ExcelErrorKind::NImpl | ExcelErrorKind::Circ | ExcelErrorKind::Cancelled)
}

/// Adds the functions to the engine's registry, once for the process.
pub fn register() {
    static ONCE: Once = Once::new();
    ONCE.call_once(|| {
        formualizer_workbook::ensure_builtins_loaded();
        let all: [(&'static str, Answer); 20] = [
            ("RENDLIO.EQ", |g, _| compare(g, |o| o == Ordering::Equal, false)),
            ("RENDLIO.NE", |g, _| compare(g, |o| o != Ordering::Equal, false)),
            ("RENDLIO.LT", |g, _| compare(g, |o| o == Ordering::Less, true)),
            ("RENDLIO.LE", |g, _| compare(g, |o| o != Ordering::Greater, true)),
            ("RENDLIO.GT", |g, _| compare(g, |o| o == Ordering::Greater, true)),
            ("RENDLIO.GE", |g, _| compare(g, |o| o != Ordering::Less, true)),
            ("RENDLIO.JOIN", |g, _| pairwise(g, join)),
            ("RENDLIO.TEXT", |g, _| each(&g[0], to_text)),
            ("RENDLIO.NUMBER", |g, _| each(&g[0], to_number)),
            ("RENDLIO.LOGICAL", |g, _| each(&g[0], to_logical)),
            ("RENDLIO.CRITERION", |g, _| each(&g[0], criterion)),
            ("RENDLIO.NO_EMPTY", |g, _| each(&g[0], no_empty)),
            ("RENDLIO.IF_EMPTY", |g, _| pairwise(g, if_empty)),
            ("RENDLIO.NUMBERS", |g, _| numbers_of(&g[0])),
            ("RENDLIO.NO_NUMERAL", |g, _| each(&g[0], no_numeral)),
            ("RENDLIO.INDEX", |g, _| indexed(g)),
            ("RENDLIO.SHOWS", |g, _| pairwise(g, shows)),
            ("RENDLIO.AND", |g, _| all_or_any(g, true)),
            ("RENDLIO.OR", |g, _| all_or_any(g, false)),
            ("RENDLIO.DATEPART", date_part),
        ];
        for (name, answer) in all {
            register_function(Arc::new(Correction { name, answer }));
        }
    });
}

fn each(given: &Given, f: fn(&LiteralValue) -> LiteralValue) -> LiteralValue {
    match given {
        Given::One(v) => f(v),
        Given::Cells(rows) => {
            array(rows.iter().map(|r| r.iter().map(f).collect::<Vec<_>>()).collect())
        }
    }
}

fn array(rows: Vec<Vec<LiteralValue>>) -> LiteralValue {
    match rows.as_slice() {
        [row] if row.len() == 1 => rows[0][0].clone(),
        _ => LiteralValue::Array(rows),
    }
}

/// Two arguments pair by pair. One value goes with every cell of the other side; where one side is
/// shorter, the pair is `#N/A`.
fn pairwise(
    given: &[Given],
    f: impl Fn(&LiteralValue, &LiteralValue) -> LiteralValue,
) -> LiteralValue {
    let size = |g: &Given| match g {
        Given::One(_) => (1, 1),
        Given::Cells(rows) => (rows.len(), rows.first().map_or(0, Vec::len)),
    };
    fn at(g: &Given, i: usize, j: usize) -> Option<&LiteralValue> {
        match g {
            Given::One(v) => Some(v),
            Given::Cells(rows) => {
                let row = rows.get(if rows.len() == 1 { 0 } else { i })?;
                row.get(if row.len() == 1 { 0 } else { j })
            }
        }
    }
    let ((r1, c1), (r2, c2)) = (size(&given[0]), size(&given[1]));
    let pair = |i, j| match (at(&given[0], i, j), at(&given[1], i, j)) {
        (Some(a), Some(b)) => f(a, b),
        _ => LiteralValue::Error(ExcelError::new(ExcelErrorKind::Na)),
    };
    array((0..r1.max(r2)).map(|i| (0..c1.max(c2)).map(|j| pair(i, j)).collect()).collect())
}

/// The first error of two values, the left one before the right.
fn error_of(a: &LiteralValue, b: &LiteralValue) -> Option<LiteralValue> {
    [a, b].into_iter().find(|v| matches!(v, LiteralValue::Error(_))).cloned()
}

fn number_of(v: &LiteralValue) -> Option<f64> {
    match v {
        LiteralValue::Text(_)
        | LiteralValue::Boolean(_)
        | LiteralValue::Empty
        | LiteralValue::Error(_) => None,
        other => other.as_serial_number(),
    }
}

/// A number as Excel reads it to compare or to cut: its first 15 digits.
fn first_digits(n: f64) -> f64 {
    format!("{n:.*e}", DIGITS - 1).parse().unwrap_or(n)
}

fn compare(given: &[Given], holds: fn(Ordering) -> bool, ordered: bool) -> LiteralValue {
    pairwise(given, |a, b| {
        error_of(a, b).unwrap_or_else(|| match order(a, b, ordered) {
            Some(o) => LiteralValue::Boolean(holds(o)),
            None => unanswered("which of two texts with signs or accents in them comes first"),
        })
    })
}

/// Excel's order of two values that are not errors. `None` where only its own collation could say.
fn order(a: &LiteralValue, b: &LiteralValue, ordered: bool) -> Option<Ordering> {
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
            let (x, y) = (number_of(a).unwrap_or(0.0), number_of(b).unwrap_or(0.0));
            // Far enough apart the digits cannot agree, and most pairs are.
            if (x - y).abs() > 1e-13 * x.abs().max(y.abs()) {
                x.total_cmp(&y)
            } else {
                first_digits(x).total_cmp(&first_digits(y))
            }
        }
        2 => {
            let text = |v: &LiteralValue| match v {
                LiteralValue::Text(t) => t.to_lowercase().replace('ß', "ss"),
                _ => String::new(),
            };
            let (x, y) = (text(a), text(b));
            let plain = |t: &str| t.chars().all(|c| c.is_ascii_alphanumeric() || " .".contains(c));
            if ordered && x != y && !x.is_empty() && !y.is_empty() && !(plain(&x) && plain(&y)) {
                return None;
            }
            x.cmp(&y)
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
fn write_number(n: f64) -> String {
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

/// What a function that cuts a number is given for one.
fn to_number(v: &LiteralValue) -> LiteralValue {
    match v {
        LiteralValue::Empty => LiteralValue::Number(0.0),
        other => number_of(other)
            .map_or_else(|| other.clone(), |n| LiteralValue::Number(first_digits(n))),
    }
}

/// The texts `TRUE` and `FALSE` are truth values where one is asked for.
fn to_logical(v: &LiteralValue) -> LiteralValue {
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
            Given::One(v) => read(v, true),
            Given::Cells(rows) => rows.iter().flatten().find_map(|v| read(v, false)),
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

/// The number a text shows.
pub fn numeral(text: &str) -> Option<f64> {
    text.trim().parse::<f64>().ok().filter(|n| n.is_finite())
}

/// 1 where a cell is a text that shows the criterion's number, else 0. Excel counts such a cell
/// with the number; the engine is asked for the numbers only.
fn shows(cell: &LiteralValue, what: &LiteralValue) -> LiteralValue {
    let number = match what {
        LiteralValue::Text(t) => numeral(t.strip_prefix('=').unwrap_or(t)),
        other => number_of(other),
    };
    let shown = match cell {
        LiteralValue::Text(t) => numeral(t),
        _ => None,
    };
    LiteralValue::Number(if number.is_some() && number == shown { 1.0 } else { 0.0 })
}

/// The criterion of `COUNTIF` and its family, as the engine reads it the way Excel does. The
/// criteria it reads differently have no answer.
fn criterion(v: &LiteralValue) -> LiteralValue {
    let text = match v {
        LiteralValue::Empty => return LiteralValue::Number(0.0),
        LiteralValue::Boolean(_) => return unanswered("a criterion that is TRUE or FALSE"),
        LiteralValue::Error(_) => return unanswered("a criterion that is an error"),
        LiteralValue::Text(t) => t.as_str(),
        other => return other.clone(),
    };
    let has_letter = |t: &str| t.chars().any(|c| c.is_alphabetic());
    let (sign, rest) = ["<>", ">=", "<=", ">", "<", "="]
        .into_iter()
        .find_map(|sign| text.strip_prefix(sign).map(|rest| (sign, rest)))
        .unwrap_or(("", text));
    let wild = rest.contains(['*', '?', '~']);
    let is_logical = rest.eq_ignore_ascii_case("TRUE") || rest.eq_ignore_ascii_case("FALSE");
    match sign {
        "" | "=" => match numeral(rest) {
            Some(n) => LiteralValue::Number(n),
            None if rest.is_empty() && sign.is_empty() => v.clone(),
            None if is_logical => unanswered("a criterion that is TRUE or FALSE"),
            // Without a letter it is a date, a pattern a number could match, or `=` for "empty".
            None if !has_letter(rest) || rest.contains('~') => unanswered("a criterion of signs"),
            None => LiteralValue::Text(rest.to_string()),
        },
        "<>" if has_letter(rest) && !wild && !is_logical && numeral(rest).is_none() => v.clone(),
        "<>" => unanswered("a criterion with <>"),
        _ if rest.is_empty() || numeral(rest).is_some() => v.clone(),
        _ => unanswered("a criterion that orders texts"),
    }
}

fn meets_empty(criterion: &LiteralValue) -> bool {
    matches!(criterion, LiteralValue::Text(t) if t.is_empty() || t.starts_with("<>"))
}

/// A criterion over ranges that were cut to the used part of their sheets, where the empty cells
/// that were cut off would count for it.
fn no_empty(v: &LiteralValue) -> LiteralValue {
    if meets_empty(v) {
        return unanswered("a criterion that the empty cells below the last used row meet");
    }
    v.clone()
}

/// How many of the cells that were cut off meet a criterion: all `cells` of them, or none.
fn if_empty(criterion: &LiteralValue, cells: &LiteralValue) -> LiteralValue {
    if meets_empty(criterion) {
        cells.clone()
    } else {
        LiteralValue::Number(0.0)
    }
}

/// What `SUM`, `MIN` or `LARGE` reads of several computed values: the numbers. The FALSE an `IF`
/// without a second branch leaves is not one of them, and the engine would count it as 0.
fn numbers_of(given: &Given) -> LiteralValue {
    let is_read = |v: &&LiteralValue| {
        !matches!(v, LiteralValue::Boolean(_) | LiteralValue::Text(_) | LiteralValue::Empty)
    };
    match given {
        Given::One(v) => v.clone(),
        Given::Cells(rows) => {
            let mut read: Vec<_> = rows.iter().flatten().filter(is_read).cloned().collect();
            // An array has to hold something, and a text is passed over; one alone would be a value.
            read.resize(read.len().max(1) + 1, LiteralValue::Text(String::new()));
            LiteralValue::Array(vec![read])
        }
    }
}

/// One of several criteria, over a sheet that holds numbers as texts.
fn no_numeral(v: &LiteralValue) -> LiteralValue {
    match number_of(v) {
        Some(_) => unanswered("several criteria, one of them a number that a text can show too"),
        None => v.clone(),
    }
}

/// `INDEX(the engine's answer, row, column, rows, columns)`: inside the range there is a cell,
/// used or not, and only outside it is `#REF!`.
fn indexed(given: &[Given]) -> LiteralValue {
    let number = |at: usize| match given.get(at) {
        Some(Given::One(v)) => number_of(v).unwrap_or(0.0),
        _ => 0.0,
    };
    let answer = match given.first() {
        Some(Given::One(v)) => v.clone(),
        Some(Given::Cells(rows)) => array(rows.clone()),
        None => LiteralValue::Empty,
    };
    let is_reference_error =
        matches!(&answer, LiteralValue::Error(e) if e.kind == ExcelErrorKind::Ref);
    let inside = |at: f64, of: f64| at >= 1.0 && at < of + 1.0;
    if is_reference_error && inside(number(1), number(3)) && inside(number(2), number(4)) {
        return LiteralValue::Empty;
    }
    answer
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
    let fixed = match (dates, part, day) {
        (DateSystem::Excel1900, "DAY", Some(0.0)) => 0.0,
        (DateSystem::Excel1900, "MONTH", Some(0.0)) => 1.0,
        (DateSystem::Excel1900, "YEAR", Some(0.0)) => 1900.0,
        (DateSystem::Excel1900, "DAY", Some(60.0)) => 29.0,
        (DateSystem::Excel1900, "WEEKNUM 2", Some(0.0)) => 1.0,
        (DateSystem::Excel1900, "WEEKNUM 21", Some(0.0)) => 52.0,
        _ => return answer.clone(),
    };
    LiteralValue::Number(fixed)
}

// -- the rewriting ------------------------------------------------------------------------------

/// `tree` with the places that differ calling the functions above.
pub fn correct(tree: &ASTNode) -> ASTNode {
    let node = map_children(tree, &mut |child| correct(child));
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
                _ => return ASTNode::new(ASTNodeType::BinaryOp { op, left, right }, None),
            };
            call(name, vec![*left, *right])
        }
        ASTNodeType::Function { name, args } => corrected_call(&plain_name(&name), args),
        _ => node,
    }
}

fn corrected_call(name: &str, mut args: Vec<ASTNode>) -> ASTNode {
    match (name, args.as_slice()) {
        ("AND", _) => return call("RENDLIO.AND", args.into_iter().map(as_range).collect()),
        ("OR", _) => return call("RENDLIO.OR", args.into_iter().map(as_range).collect()),
        ("NOT" | "IF", [first, ..]) => args[0] = call("RENDLIO.LOGICAL", vec![first.clone()]),
        ("TEXT", [value, format]) => {
            if let ASTNodeType::Literal(LiteralValue::Text(format)) = &format.node_type {
                return text(value, format);
            }
        }
        // Excel cuts the shifted number at 15 digits: ROUND(1.005,2) is 1.01.
        ("ROUND" | "ROUNDUP" | "ROUNDDOWN" | "TRUNC", [value, places]) => {
            if let Some(n @ 1..=9) = whole(places) {
                let scale = literal(LiteralValue::Number(10f64.powi(n)));
                let shifted = operator("*", value.clone(), scale.clone());
                let zero = literal(LiteralValue::Number(0.0));
                return operator("/", call(name, vec![number(shifted), zero]), scale);
            }
        }
        ("SUM" | "MIN" | "MAX" | "AVERAGE" | "COUNT" | "MEDIAN", _) => {
            return call(name, args.into_iter().map(numbers).collect());
        }
        ("LARGE" | "SMALL", [values, _]) => args[0] = numbers(values.clone()),
        ("DAY" | "MONTH" | "YEAR", [serial]) => return date(name, serial.clone()),
        // Both take an empty cell and a numeral for a number, and the engine does not.
        ("ISEVEN" | "ISODD", [value]) => {
            args[0] = operator("+", value.clone(), literal(LiteralValue::Number(0.0)));
        }
        ("WEEKNUM", [serial, kind]) => {
            if let Some(n @ (2 | 21)) = whole(kind) {
                let which = literal(LiteralValue::Text(format!("WEEKNUM {n}")));
                let serial = number(serial.clone());
                let answer = call(name, vec![serial.clone(), kind.clone()]);
                return call("RENDLIO.DATEPART", vec![which, serial, answer]);
            }
        }
        ("VLOOKUP", [what, table, column, exact]) if is_false(exact) => {
            if let Some((first, found)) = whole(column).and_then(|n| two_columns(table, n)) {
                let zero = literal(LiteralValue::Number(0.0));
                let row = call("MATCH", vec![what.clone(), first, zero]);
                return call("INDEX", vec![found, row]);
            }
        }
        ("COUNTIF", [range, what]) => {
            if matches!(&what.node_type, ASTNodeType::Literal(LiteralValue::Text(t)) if t == "<>") {
                return call("COUNTA", vec![range.clone()]);
            }
        }
        _ => {}
    }
    if name == "INDEX" {
        return index(args);
    }
    let args = args
        .into_iter()
        .enumerate()
        .map(|(at, arg)| match asks_for(name, at) {
            Asks::Number => number(arg),
            Asks::Text if !matches!(arg.node_type, ASTNodeType::Literal(LiteralValue::Text(_))) => {
                call("RENDLIO.TEXT", vec![arg])
            }
            Asks::Criterion => call("RENDLIO.CRITERION", vec![arg]),
            _ => arg,
        })
        .collect();
    call(name, args)
}

enum Asks {
    Anything,
    /// A number that is cut to a whole one, a digit or a day.
    Number,
    Text,
    Criterion,
}

fn asks_for(name: &str, at: usize) -> Asks {
    match (name, at) {
        (
            "INT" | "ROUND" | "ROUNDUP" | "ROUNDDOWN" | "TRUNC" | "ISEVEN" | "ISODD" | "WEEKDAY",
            0,
        )
        | ("LEFT" | "RIGHT", 1)
        | ("DATE", _)
        | ("MID", 1 | 2) => Asks::Number,
        ("LEN" | "LEFT" | "RIGHT" | "MID" | "UPPER" | "LOWER" | "TRIM", 0)
        | ("EXACT" | "FIND" | "SEARCH", 0 | 1)
        | ("SUBSTITUTE", 0..=2)
        | ("CONCATENATE", _) => Asks::Text,
        ("COUNTIF" | "SUMIF", 1) => Asks::Criterion,
        ("COUNTIFS", at) if at % 2 == 1 => Asks::Criterion,
        ("SUMIFS", at) if at > 0 && at % 2 == 0 => Asks::Criterion,
        _ => Asks::Anything,
    }
}

/// The first and the `n`th column of a table, where both are columns of it for every cell the rule
/// covers.
fn two_columns(table: &ASTNode, n: i32) -> Option<(ASTNode, ASTNode)> {
    let ASTNodeType::Reference { original, reference } = &table.node_type else {
        return None;
    };
    let column = |offset: u32| {
        let mut one = reference.clone();
        if let ReferenceType::Range {
            start_col: Some(left),
            end_col: Some(right),
            start_col_abs,
            end_col_abs,
            ..
        } = &mut one
        {
            if start_col_abs == end_col_abs && *left + offset <= *right {
                *left += offset;
                *right = *left;
                let original = original.clone();
                return Some(ASTNode::new(
                    ASTNodeType::Reference { original, reference: one },
                    None,
                ));
            }
        }
        None
    };
    Some((column(0)?, column(u32::try_from(n).ok()?.checked_sub(1)?)?))
}

/// `INDEX` over a range, with the size of the range beside it for [`indexed`].
fn index(args: Vec<ASTNode>) -> ASTNode {
    let size = |r: &ReferenceType| {
        let ReferenceType::Range { start_row, start_col, end_row, end_col, .. } = r else {
            return None;
        };
        let along = |a: &Option<u32>, z: &Option<u32>, all: i64| match (a, z) {
            (Some(a), Some(z)) => i64::from(a.abs_diff(*z)) + 1,
            _ => all,
        };
        Some((
            along(start_row, end_row, crate::reanchor::MAX_ROW),
            along(start_col, end_col, crate::reanchor::MAX_COL),
        ))
    };
    let of = match args.first().map(|a| &a.node_type) {
        Some(ASTNodeType::Reference { reference, .. }) => size(reference),
        _ => None,
    };
    let (Some((rows, columns)), Some(first)) = (of, args.get(1).cloned()) else {
        return call("INDEX", args);
    };
    let one = || literal(LiteralValue::Int(1));
    // One number over a single row counts its columns.
    let (row, column) = match args.get(2) {
        Some(second) => (first, second.clone()),
        None if rows == 1 => (one(), first),
        None => (first, one()),
    };
    let size = [rows, columns].map(|n| literal(LiteralValue::Int(n)));
    let answer = call("INDEX", args);
    call("RENDLIO.INDEX", [answer, row, column].into_iter().chain(size).collect())
}

/// What a sheet holds, as far as `COUNTIF` and its family have to know.
#[derive(Default)]
pub struct Used {
    /// The last row and the last column with a value.
    pub rows: u32,
    pub columns: u32,
    /// The columns where a text shows a number.
    pub numerals: BTreeSet<u32>,
}

/// `tree` with every `COUNTIF`, `COUNTIFS`, `SUMIF` and `SUMIFS` asked so that the engine answers
/// like Excel. Done for every evaluated cell, because a relative range moves with it; `used` tells
/// about a sheet, `None` being the rule's own.
///
/// * The ranges are cut to the used part of their sheets. Past it the engine compares in another
///   way: an empty cell is 0 there. A count adds the cells that were cut off where an empty cell
///   meets its criterion.
/// * A number is counted twice in a column that holds numbers as texts, once among the numbers and
///   once among the texts. The engine's own text comparison finds a number in a text or not,
///   depending on how the cell came into its store.
pub fn by_criteria<'u>(tree: &ASTNode, used: &dyn Fn(Option<&str>) -> &'u Used) -> ASTNode {
    let (name, args) = match &tree.node_type {
        ASTNodeType::Function { name, args } if is_by_criteria(name) => (name.as_str(), args),
        _ => return map_children(tree, &mut |child| by_criteria(child, used)),
    };
    // The cells that are summed: `SUMIF` takes as many as it looks at, from the first one on.
    let summed = match name {
        "SUMIF" => Some(2),
        "SUMIFS" => Some(0),
        _ => None,
    };
    let mut keep = (u32::MAX, u32::MAX);
    let mut cells = 0;
    let mut has_numerals = false;
    for (at, part) in args.iter().enumerate().filter_map(|(i, a)| Some((i, used_part(a, used)?))) {
        if name == "SUMIF" && summed == Some(at) {
            continue;
        }
        keep = (keep.0.min(part.rows), keep.1.min(part.columns));
        has_numerals |= part.has_numerals && summed != Some(at);
        cells = part.cells;
    }
    let cut_off = cells.saturating_sub(u64::from(keep.0) * u64::from(keep.1));
    let several = args.iter().filter(|arg| is_criterion(arg)).count() > 1;
    let is_one_count = !several && name.starts_with("COUNT");
    let mut what = None;
    let is_empty = keep.0 == 0 || keep.1 == 0;
    let args: Vec<ASTNode> = args
        .iter()
        .enumerate()
        .map(|(at, arg)| {
            if !is_criterion(arg) {
                return match name {
                    _ if is_empty => arg.clone(),
                    "SUMIF" if summed == Some(at) => as_large_as(arg, keep),
                    _ => first_part(arg, keep),
                };
            }
            let mut asked = by_criteria(arg, used);
            if cut_off > 0 && !is_one_count {
                asked = call("RENDLIO.NO_EMPTY", vec![asked]);
            }
            if several && has_numerals {
                asked = call("RENDLIO.NO_NUMERAL", vec![asked]);
            }
            if let ASTNodeType::Function { args, .. } = &arg.node_type {
                what = Some(by_criteria(&args[0], used));
            }
            asked
        })
        .collect();
    let zero = || literal(LiteralValue::Number(0.0));
    let of_empty = |criterion: &ASTNode| {
        let cells = if is_one_count { cut_off as f64 } else { 0.0 };
        let cells = literal(LiteralValue::Number(cells));
        call("RENDLIO.IF_EMPTY", vec![criterion.clone(), cells])
    };
    let criteria = args.iter().filter(|a| used_part(a, used).is_none());
    if is_empty {
        // Nothing but empty cells. Every criterion is still asked, for what has no answer.
        return criteria.fold(zero(), |sum, asked| operator("+", sum, of_empty(asked)));
    }
    let mut numbers = call(name, args.clone());
    if cut_off > 0 && is_one_count {
        numbers = criteria.fold(numbers, |sum, asked| operator("+", sum, of_empty(asked)));
    }
    match what {
        Some(what) if has_numerals && !several => {
            let (range, sum) = match name {
                "COUNTIF" | "COUNTIFS" => (&args[0], None),
                "SUMIF" => (&args[0], Some(args.get(2).unwrap_or(&args[0]).clone())),
                _ => (&args[1], Some(args[0].clone())),
            };
            let shown = call("RENDLIO.SHOWS", vec![range.clone(), what]);
            let texts = call("SUMPRODUCT", core::iter::once(shown).chain(sum).collect());
            operator("+", numbers, texts)
        }
        _ => numbers,
    }
}

/// Whether `node` is a criterion that [`by_criteria`] still has to find where it is.
pub fn is_criterion(node: &ASTNode) -> bool {
    matches!(&node.node_type, ASTNodeType::Function { name, .. } if name == "RENDLIO.CRITERION")
}

fn is_by_criteria(name: &str) -> bool {
    matches!(name, "COUNTIF" | "COUNTIFS" | "SUMIF" | "SUMIFS")
}

/// The part of a reference that lies in the used part of its sheet.
struct UsedPart {
    rows: u32,
    columns: u32,
    /// All cells of the reference, used or not.
    cells: u64,
    has_numerals: bool,
}

fn used_part<'u>(arg: &ASTNode, used: &dyn Fn(Option<&str>) -> &'u Used) -> Option<UsedPart> {
    let ASTNodeType::Reference { reference, .. } = &arg.node_type else {
        return None;
    };
    let along = |a: Option<u32>, z: Option<u32>, last: u32, end: i64| {
        let a = a.unwrap_or(1);
        let whole = z.unwrap_or(end as u32).saturating_sub(a) + 1;
        (whole.min((last + 1).saturating_sub(a)), u64::from(whole))
    };
    let (sheet, rows, columns) = match reference {
        ReferenceType::Cell { sheet, row, col, .. } => {
            (sheet, (Some(*row), Some(*row)), (Some(*col), Some(*col)))
        }
        ReferenceType::Range { sheet, start_row, start_col, end_row, end_col, .. } => {
            (sheet, (*start_row, *end_row), (*start_col, *end_col))
        }
        _ => return None,
    };
    let sheet = used(sheet.as_deref());
    let from = columns.0.unwrap_or(1);
    let (rows, all_rows) = along(rows.0, rows.1, sheet.rows, crate::reanchor::MAX_ROW);
    let (columns, all_columns) =
        along(columns.0, columns.1, sheet.columns, crate::reanchor::MAX_COL);
    Some(UsedPart {
        rows,
        columns,
        cells: all_rows * all_columns,
        has_numerals: sheet.numerals.range(from..from.saturating_add(columns)).next().is_some(),
    })
}

/// The first `keep` rows and columns of a range.
fn first_part(arg: &ASTNode, keep: (u32, u32)) -> ASTNode {
    let mut arg = arg.clone();
    if let ASTNodeType::Reference {
        reference: ReferenceType::Range { start_row, start_col, end_row, end_col, .. },
        ..
    } = &mut arg.node_type
    {
        for (a, z, keep) in [(start_row, end_row, keep.0), (start_col, end_col, keep.1)] {
            let from = a.unwrap_or(1);
            let to = from.saturating_add(keep - 1);
            *a = Some(from);
            *z = Some(z.map_or(to, |z| z.min(to)));
        }
    }
    arg
}

/// The range of `size` rows and columns that begins where `arg` does.
fn as_large_as(arg: &ASTNode, size: (u32, u32)) -> ASTNode {
    let mut arg = as_range(arg.clone());
    if let ASTNodeType::Reference {
        reference: ReferenceType::Range { start_row, start_col, end_row, end_col, .. },
        ..
    } = &mut arg.node_type
    {
        for (a, z, size) in [(start_row, end_row, size.0), (start_col, end_col, size.1)] {
            let from = a.unwrap_or(1);
            *a = Some(from);
            *z = Some(from.saturating_add(size - 1));
        }
    }
    arg
}

fn is_false(node: &ASTNode) -> bool {
    matches!(&node.node_type, ASTNodeType::Literal(LiteralValue::Boolean(false)))
        || whole(node) == Some(0)
}

/// `TEXT` with the formats the engine gets wrong, said with functions it gets right. A value that
/// is no number comes back as it is.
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
    let weekday = || call("WEEKDAY", vec![number(value.clone())]);
    let part = |name| date(name, value.clone());
    let as_text = |n: ASTNode| call("RENDLIO.TEXT", vec![n]);
    let rounded = |places: i64| {
        corrected_call("ROUND", vec![value.clone(), literal(LiteralValue::Int(places))])
    };
    // `YYYY` is `yyyy`; a letter that stands for itself keeps its case.
    let is_date =
        format.chars().all(|c| !c.is_alphabetic() || "dmyhs".contains(c.to_ascii_lowercase()));
    let format = if is_date { format.to_ascii_lowercase() } else { format.to_string() };
    let said = match format.as_str() {
        "ddd" => pick(weekday(), &DAYS, true),
        "dddd" => pick(weekday(), &DAYS, false),
        "mmm" => pick(part("MONTH"), &MONTHS, true),
        "mmmm" => pick(part("MONTH"), &MONTHS, false),
        "d" => as_text(part("DAY")),
        "m" => as_text(part("MONTH")),
        "yy" => call("RIGHT", vec![as_text(part("YEAR")), literal(LiteralValue::Number(2.0))]),
        "0" => as_text(rounded(0)),
        // The engine rounds a half to the even digit.
        "#,##0" => call("TEXT", vec![rounded(0), word(&format)]),
        "0.00" | "#,##0.00" | "0%" => call("TEXT", vec![rounded(2), word(&format)]),
        _ => return call("TEXT", vec![value.clone(), word(&format)]),
    };
    call("IFERROR", vec![said, value.clone()])
}

fn date(part: &str, serial: ASTNode) -> ASTNode {
    let which = literal(LiteralValue::Text(part.to_string()));
    let serial = number(serial);
    call("RENDLIO.DATEPART", vec![which, serial.clone(), call(part, vec![serial])])
}

/// The whole number a literal is.
fn whole(node: &ASTNode) -> Option<i32> {
    match &node.node_type {
        ASTNodeType::Literal(LiteralValue::Int(n)) => i32::try_from(*n).ok(),
        ASTNodeType::Literal(LiteralValue::Number(n)) if n.fract() == 0.0 => Some(*n as i32),
        _ => None,
    }
}

fn literal(v: LiteralValue) -> ASTNode {
    ASTNode::new(ASTNodeType::Literal(v), None)
}

/// Several computed values as the numbers among them. A reference stays one, and one value too.
fn numbers(arg: ASTNode) -> ASTNode {
    match &arg.node_type {
        ASTNodeType::Reference { .. } | ASTNodeType::Literal(_) | ASTNodeType::Omitted => arg,
        _ => call("RENDLIO.NUMBERS", vec![arg]),
    }
}

fn number(arg: ASTNode) -> ASTNode {
    call("RENDLIO.NUMBER", vec![arg])
}

fn operator(op: &str, left: ASTNode, right: ASTNode) -> ASTNode {
    let (left, right) = (Box::new(left), Box::new(right));
    ASTNode::new(ASTNodeType::BinaryOp { op: op.to_string(), left, right }, None)
}

fn call(name: &str, args: Vec<ASTNode>) -> ASTNode {
    ASTNode::new(ASTNodeType::Function { name: name.to_string(), args }, None)
}

/// A single cell as a range of one, which is how the engine still says that it was a reference.
fn as_range(node: ASTNode) -> ASTNode {
    let ASTNodeType::Reference {
        original,
        reference: ReferenceType::Cell { sheet, row, col, row_abs, col_abs },
    } = node.node_type
    else {
        return node;
    };
    let reference = ReferenceType::Range {
        sheet,
        start_row: Some(row),
        start_col: Some(col),
        end_row: Some(row),
        end_col: Some(col),
        start_row_abs: row_abs,
        start_col_abs: col_abs,
        end_row_abs: row_abs,
        end_col_abs: col_abs,
    };
    ASTNode::new(ASTNodeType::Reference { original, reference }, None)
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
    fn a_criterion_the_engine_reads_differently_has_no_answer() {
        let text = |t: &str| LiteralValue::Text(t.to_string());
        for (given, expected) in [
            (LiteralValue::Empty, LiteralValue::Number(0.0)),
            (LiteralValue::Number(5.0), LiteralValue::Number(5.0)),
            (text("5"), LiteralValue::Number(5.0)),
            (text("=5"), LiteralValue::Number(5.0)),
            (text(" 5 "), LiteralValue::Number(5.0)),
            (text("open"), text("open")),
            (text("=open"), text("open")),
            (text("op*"), text("op*")),
            (text("<>open"), text("<>open")),
            (text(">=5"), text(">=5")),
            (text(""), text("")),
        ] {
            assert_eq!(criterion(&given), expected);
            assert_eq!(take_unanswered(), None, "{given:?}");
        }
        for given in [
            "*",
            "?*",
            "5*",
            "x~*y",
            "<>5",
            "<>1e3",
            "<>TRUE",
            "<>",
            "=",
            ">b",
            "TRUE",
            "2026-12-29",
        ] {
            criterion(&text(given));
            assert!(take_unanswered().is_some(), "{given}");
        }
        // A number is counted among the texts that show it, and nothing else is.
        let one = LiteralValue::Number(1.0);
        let seven = LiteralValue::Number(7.0);
        assert_eq!(shows(&text("007"), &seven), one);
        assert_eq!(shows(&text("7.0"), &text("=7")), one);
        for cell in [seven.clone(), text("8"), text("open"), LiteralValue::Empty] {
            assert_ne!(shows(&cell, &seven), one, "{cell:?}");
        }
    }
}
