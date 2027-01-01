//! `COUNTIF`, `COUNTIFS`, `SUMIF` and `SUMIFS`: which cells meet a criterion.
//!
//! They are counted here and not by the engine, which reads a criterion otherwise than Excel in more
//! ways than there are words for: it cuts the spaces off a text, takes `%` and `_` for signs of a
//! pattern, counts no text that shows a number, compares numbers to the last bit, and adds amounts in
//! an order of its own. In Excel:
//!
//! * a number counts the texts that show it too, `7` the cells `7`, `"7"` and `"007"`, over 15 digits;
//!   `<>7` leaves out the numbers only;
//! * a text counts the same text, its spaces included, and no number;
//! * `*` and `?` make a [`Pattern`], which only a text can meet, and a `~` is a sign only beside them;
//! * `TRUE`, `#N/A` and their like count the cells that hold them, and no text;
//! * `""` counts an empty text and an empty cell, `=` the empty cell alone; `>` alone counts nothing;
//! * an empty criterion cell is the number 0, and a criterion of more than 255 characters `#VALUE!`;
//! * `SUMIF` adds the amounts row by row, and an error among them is its answer.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`).

use std::cmp::Ordering;

use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};

use crate::cells::{fold, Block, Cells, Key};
use crate::corrections::{digits_of, error, first_digits, number_of, text_order, unanswered};
use crate::given::Given;
use crate::lookup::LONGEST;
use crate::pattern::{Pattern, IN_A_CELL};
use crate::reading::{could_be, could_be_same, read, Reading};

/// What one criterion asks of a cell.
enum Wanted {
    /// A number between these two, which begin with the same 15 digits, or a text that shows one.
    Number(f64, f64),
    Text(String),
    /// The same text, or anything that Excel reads the same number in.
    Unsure(String),
    Truth(bool),
    Error(ExcelErrorKind),
    /// A number on this side of the two.
    Above(&'static str, f64, f64),
    /// A text on this side of it.
    After(&'static str, String),
    Pattern(Pattern),
    /// Nothing in it, or an empty text.
    Blank,
    /// Nothing in it at all.
    Nothing,
    Never,
    Not(Box<Wanted>),
}

impl Wanted {
    /// `Err` holds the answer of the whole call.
    fn read(v: &LiteralValue, dates: DateSystem) -> Result<Wanted, LiteralValue> {
        let number = |n: f64| {
            let (low, high) = digits_of(first_digits(n));
            Wanted::Number(low, high)
        };
        let text = match v {
            LiteralValue::Empty => return Ok(number(0.0)),
            LiteralValue::Boolean(b) => return Ok(Wanted::Truth(*b)),
            LiteralValue::Error(e) => return Ok(Wanted::Error(e.kind)),
            LiteralValue::Text(t) => t.as_str(),
            other => {
                return number_of(other)
                    .map(number)
                    .ok_or_else(|| unanswered("a criterion that is neither a number nor a text"))
            }
        };
        if text.encode_utf16().count() > LONGEST {
            return Err(error(ExcelErrorKind::Value));
        }
        let (sign, rest) = ["<>", ">=", "<=", ">", "<", "="]
            .into_iter()
            .find_map(|sign| text.strip_prefix(sign).map(|rest| (sign, rest)))
            .unwrap_or(("", text));
        let equal = || {
            if rest.is_empty() {
                return Wanted::Nothing;
            }
            if let Some(kind) = error_named(rest) {
                return Wanted::Error(kind);
            }
            for truth in [true, false] {
                if rest.eq_ignore_ascii_case(if truth { "TRUE" } else { "FALSE" }) {
                    return Wanted::Truth(truth);
                }
            }
            match read(rest, dates) {
                Reading::Number(n) => number(n),
                Reading::Unsure => Wanted::Unsure(rest.to_string()),
                Reading::No if rest.contains(['*', '?']) => Wanted::Pattern(Pattern::read(rest)),
                Reading::No => Wanted::Text(fold(rest)),
            }
        };
        Ok(match sign {
            "" if rest.is_empty() => Wanted::Blank,
            "" | "=" => equal(),
            "<>" => Wanted::Not(Box::new(equal())),
            _ if rest.is_empty() => Wanted::Never,
            _ => match read(rest, dates) {
                Reading::Number(n) => {
                    let (low, high) = digits_of(first_digits(n));
                    Wanted::Above(sign, low, high)
                }
                Reading::Unsure => {
                    return Err(unanswered(
                        "a criterion that Excel may read as a date or an amount",
                    ))
                }
                Reading::No if error_named(rest).is_some() || is_truth(rest) => {
                    return Err(unanswered("a criterion that orders truth values or errors"))
                }
                Reading::No => Wanted::After(sign, rest.to_string()),
            },
        })
    }

    /// The pattern that a text is to be, or not to be.
    fn pattern(&self) -> Option<&Pattern> {
        match self {
            Wanted::Pattern(pattern) => Some(pattern),
            Wanted::Not(wanted) => wanted.pattern(),
            _ => None,
        }
    }

    /// Whether a cell is one. `None` where only Excel can say what stands in it. A pattern is held
    /// against `units`, the text of the cell.
    fn meets(&self, v: &LiteralValue, units: Option<&[u16]>, dates: DateSystem) -> Option<bool> {
        let is_between = |n: f64, low: f64, high: f64| (low..=high).contains(&n);
        Some(match (self, v) {
            (Wanted::Not(wanted), v) => match (wanted.as_ref(), v) {
                // `<>7` leaves out the number and not the texts that show it.
                (Wanted::Number(..), LiteralValue::Text(_)) => true,
                (Wanted::Unsure(text), LiteralValue::Text(t)) if fold(t) == fold(text) => {
                    return None
                }
                (wanted, v) => !wanted.meets(v, units, dates)?,
            },
            (Wanted::Never, _) => false,
            (Wanted::Nothing, v) => *v == LiteralValue::Empty,
            (Wanted::Blank, LiteralValue::Text(t)) => t.is_empty(),
            (Wanted::Blank, v) => *v == LiteralValue::Empty,
            (Wanted::Truth(a), LiteralValue::Boolean(b)) => a == b,
            (Wanted::Error(a), LiteralValue::Error(b)) => *a == b.kind,
            (Wanted::Number(low, high), LiteralValue::Text(t)) => match read(t, dates) {
                Reading::Number(n) => is_between(n, *low, *high),
                Reading::Unsure if could_be(t, *low) => return None,
                _ => false,
            },
            (Wanted::Text(a), LiteralValue::Text(b)) => is_same(a, b),
            (Wanted::Pattern(p), _) => units.is_some_and(|text| p.is_all_of(text)),
            (Wanted::Unsure(a), LiteralValue::Text(b)) => return could_be_same(a, b, dates),
            (Wanted::After(sign, a), LiteralValue::Text(b)) => {
                let order = text_order(b, a)?;
                match *sign {
                    ">" => order == Ordering::Greater,
                    ">=" => order != Ordering::Less,
                    "<" => order == Ordering::Less,
                    _ => order != Ordering::Greater,
                }
            }
            (_, LiteralValue::Text(_) | LiteralValue::Boolean(_) | LiteralValue::Error(_)) => false,
            (wanted, v) => {
                let Some(n) = number_of(v) else {
                    return Some(false);
                };
                match wanted {
                    Wanted::Number(low, high) => is_between(n, *low, *high),
                    Wanted::Above(sign, low, high) => match *sign {
                        ">" => n > *high,
                        ">=" => n >= *low,
                        "<" => n < *low,
                        _ => n <= *high,
                    },
                    Wanted::Unsure(text) if could_be(text, n) => return None,
                    _ => false,
                }
            }
        })
    }

    /// What a cell that meets it is equal to, where that is one thing.
    fn key(&self) -> Option<Key> {
        match self {
            Wanted::Number(low, _) => Some(Key::number(*low)),
            Wanted::Text(text) => Some(Key::Text(text.clone())),
            Wanted::Truth(b) => Some(Key::Truth(*b)),
            Wanted::Error(kind) => Some(Key::Error(*kind)),
            _ => None,
        }
    }
}

/// Whether a text is the folded one.
fn is_same(folded: &str, text: &str) -> bool {
    if text.is_ascii() {
        text.eq_ignore_ascii_case(folded)
    } else {
        fold(text) == folded
    }
}

fn is_truth(text: &str) -> bool {
    text.eq_ignore_ascii_case("TRUE") || text.eq_ignore_ascii_case("FALSE")
}

fn error_named(text: &str) -> Option<ExcelErrorKind> {
    use ExcelErrorKind::{Div, Na, Name, Null, Num, Ref, Value};
    [Null, Div, Value, Ref, Name, Num, Na]
        .into_iter()
        .find(|kind| kind.to_string().eq_ignore_ascii_case(text))
}

/// `name(args)`, the ranges being cells and the criteria values. `None` leaves it to the engine where
/// an argument is something else. `look` is told how many cells were looked at, and says whether there
/// may be so many. Where patterns go through long texts, a place counts for several.
pub fn answer(
    name: &str,
    args: &[Given],
    dates: DateSystem,
    cells: impl Fn(Block) -> Option<Cells>,
    look: impl Fn(usize) -> bool,
) -> Option<LiteralValue> {
    let range = |at: usize| match args.get(at) {
        Some(Given::Cells(cells)) => Some(cells),
        _ => None,
    };
    let (sum, pairs) = match name {
        "SUMIF" | "AVERAGEIF" => (range(2).or_else(|| range(0)), &args[..args.len().min(2)]),
        "SUMIFS" | "AVERAGEIFS" | "MAXIFS" | "MINIFS" => (range(0), &args[args.len().min(1)..]),
        _ => (None, args),
    };
    let is_count = name.starts_with("COUNT");
    if !is_count && sum.is_none() || pairs.is_empty() || pairs.len() % 2 == 1 {
        return None;
    }
    let mut conditions = Vec::new();
    for pair in pairs.chunks(2) {
        let Given::Cells(range) = &pair[0] else {
            return None;
        };
        match Wanted::read(&pair[1].value(), dates) {
            Ok(wanted) => conditions.push((range, wanted)),
            Err(answer) => return Some(answer),
        }
    }
    let size = |cells: &Cells| (cells.block.rows, cells.block.columns);
    let (rows, columns) = size(conditions[0].0);
    let sum = match sum {
        // `SUMIF` adds as many cells as it looks at, from the first one on.
        Some(sum) if name.ends_with("IF") => Some(cells(sum.block.part((0, 0), (rows, columns)))?),
        other => other.cloned(),
    };
    if conditions.iter().map(|(range, _)| *range).chain(&sum).any(|c| size(c) != (rows, columns)) {
        return Some(error(ExcelErrorKind::Value));
    }
    Some(match sum {
        None => count(&conditions, dates, look).map_or_else(|why| why, LiteralValue::Number),
        Some(sum) => {
            let (mut total, mut met) = (0.0, 0_u32);
            let (mut least, mut most) = (f64::INFINITY, f64::NEG_INFINITY);
            let mut failed = None;
            let answer = each(&conditions, Some(&sum), dates, look, |down, across| {
                match sum.at(down, across) {
                    e @ LiteralValue::Error(_) => {
                        failed.get_or_insert_with(|| e.clone());
                    }
                    v => {
                        if let Some(n) = number_of(v) {
                            (total, met) = (total + n, met + 1);
                            (least, most) = (least.min(n), most.max(n));
                        }
                    }
                }
            });
            answer.err().or(failed).unwrap_or_else(|| match name {
                "AVERAGEIF" | "AVERAGEIFS" if met == 0 => error(ExcelErrorKind::Div),
                "AVERAGEIF" | "AVERAGEIFS" => LiteralValue::Number(total / f64::from(met)),
                "MAXIFS" if met > 0 => LiteralValue::Number(most),
                "MINIFS" if met > 0 => LiteralValue::Number(least),
                _ => LiteralValue::Number(total),
            })
        }
    })
}

/// A range and what is asked of its cells. All of them are of one size.
type Condition<'a> = (&'a Cells, Wanted);

fn count(
    conditions: &[Condition],
    dates: DateSystem,
    look: impl Fn(usize) -> bool,
) -> Result<f64, LiteralValue> {
    if let [(range, wanted)] = conditions {
        if let Some(key) = wanted.key().filter(|key| !range.has_unsure(key)) {
            return Ok(range.count_places(&key) as f64);
        }
    }
    let mut found = 0_u64;
    let looked_at = each(conditions, None, dates, look, |_, _| found += 1)?;
    // The others are empty in every range.
    let rest = conditions[0].0.block.count() - looked_at;
    let is_met =
        |(_, wanted): &Condition| wanted.meets(&LiteralValue::Empty, None, dates) == Some(true);
    if rest > 0 && conditions.iter().all(is_met) {
        found += rest;
    }
    Ok(found as f64)
}

/// Calls `with` for every place that meets the conditions, row by row, and says how many it looked at:
/// all that hold something in one of the ranges or in `sum`, or fewer where the others meet nothing.
/// `Err` where nobody but Excel can say whether one does, or where there are too many for `look`.
fn each(
    conditions: &[Condition],
    sum: Option<&Cells>,
    dates: DateSystem,
    look: impl Fn(usize) -> bool,
    mut with: impl FnMut(u32, u32),
) -> Result<u64, LiteralValue> {
    // The work of all places, in units of a text.
    let mut work = 0;
    let mut meet = |down: u32, across: u32| {
        let (mut is_met, mut is_sure, mut work_here) = (true, true, 0);
        for (range, wanted) in conditions {
            let pattern = wanted.pattern();
            let units = pattern.and_then(|_| range.units_at(down, across));
            work_here += pattern.zip(units).map_or(0, |(pattern, text)| pattern.work(text));
            match wanted.meets(range.at(down, across), units, dates) {
                Some(true) => {}
                Some(false) => {
                    is_met = false;
                    break;
                }
                None => is_sure = false,
            }
        }
        work += work_here.max(IN_A_CELL);
        if !is_met {
            return Ok(());
        }
        if !is_sure {
            return Err(unanswered("a text beside a criterion that Excel may read in another way"));
        }
        with(down, across);
        Ok(())
    };
    // A condition that is met in few places leaves few to look at.
    let keyed = conditions.iter().filter_map(|(range, wanted)| Some((range, wanted.key()?)));
    let places = match keyed.min_by_key(|(range, key)| range.count_places(key)) {
        Some((range, key)) => range.places(&key),
        None => {
            let ranges = conditions.iter().map(|(range, _)| *range).chain(sum);
            let filled = ranges.flat_map(|c| c.filled().map(|(down, across, _)| (down, across)));
            let mut all: Vec<_> = filled.collect();
            // What is in order already, one range after the other, is merged and not sorted.
            all.sort();
            all.dedup();
            all
        }
    };
    let looked = places.iter().try_for_each(|(down, across)| meet(*down, *across));
    if !look(work / IN_A_CELL) {
        return Err(error(ExcelErrorKind::Value));
    }
    looked.map(|()| places.len() as u64)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::cells::tests::{column, text};
    use crate::corrections::take_unanswered;

    /// What `COUNTIF` says over the cells, and `None` for no answer.
    fn count_if(cells: &[LiteralValue], criterion: LiteralValue) -> Option<f64> {
        let wanted = Wanted::read(&criterion, DateSystem::Excel1900).ok()?;
        count(&[(&column(3, cells), wanted)], DateSystem::Excel1900, |_| true).ok()
    }

    #[test]
    fn a_criterion_counts_what_excel_counts() {
        let error = LiteralValue::Error(formualizer_common::ExcelError::new(ExcelErrorKind::Na));
        let cells = [
            LiteralValue::Number(7.0),
            text("007"),
            text("Smith "),
            text("smith"),
            text("5% VAT"),
            text("in_progress"),
            text("in progress"),
            text("a*b"),
            LiteralValue::Boolean(true),
            text("TRUE"),
            error,
            text("#N/A"),
            text(""),
            LiteralValue::Empty,
            LiteralValue::Number(0.1 + 0.2),
            LiteralValue::Number(0.0),
        ];
        for (criterion, expected) in [
            ("7", 2.0),
            ("<>7", 15.0),
            ("smith", 1.0),
            ("Smith ", 1.0),
            ("<>smith", 15.0),
            ("in_progress", 1.0),
            ("*%*", 1.0),
            ("in?progress", 2.0),
            ("a~*b", 1.0),
            ("a*b", 1.0),
            ("*", 10.0),
            ("?*", 9.0),
            ("<>*", 6.0),
            ("true", 1.0),
            ("#n/a", 1.0),
            ("", 2.0),
            ("=", 1.0),
            ("<>", 15.0),
            (">", 0.0),
            (">0", 2.0),
            (">0.3", 1.0),
            (">=0.3", 2.0),
            ("0.3", 1.0),
            (">in", 5.0),
            ("x~", 0.0),
        ] {
            assert_eq!(count_if(&cells, text(criterion)), Some(expected), "{criterion}");
        }
        assert_eq!(count_if(&cells, LiteralValue::Empty), Some(1.0));
        assert_eq!(count_if(&cells, LiteralValue::Boolean(true)), Some(1.0));
        assert_eq!(count_if(&cells, text(&"x".repeat(256))), None);
    }

    /// Ten texts of 480 letters, and what is asked of each: how many cells they count for.
    #[test]
    fn a_place_counts_for_what_the_patterns_go_through() {
        let texts = column(1, &vec![text(&"x".repeat(480)); 10]);
        for (criteria, expected) in [
            (&["*y*"][..], 50),
            (&["<>*y*"], 50),
            (&["x*"], 10),
            (&["*y"], 10),
            (&["x?*y"], 10),
            (&[">y"], 10),
            (&["<>*y*", "<>*z*", ">a"], 100),
            // What the first of them does not meet is not held against the others.
            (&["*y*", "*x*", "<>*z*"], 50),
            (&["y*", "*x*"], 10),
        ] {
            let read =
                |c: &&str| Wanted::read(&text(c), DateSystem::Excel1900).expect("a criterion");
            let conditions: Vec<_> = criteria.iter().map(|c| (&texts, read(c))).collect();
            let looked_at = std::cell::Cell::new(0);
            let look = |cells| {
                looked_at.set(cells);
                true
            };
            count(&conditions, DateSystem::Excel1900, look).expect("a number");
            assert_eq!(looked_at.get(), expected, "{criteria:?}");
        }
    }

    #[test]
    fn a_text_that_a_setting_decides_is_counted_where_it_can_be() {
        let days = ["1/2/2026", "13/2/2026", "1/2/2026", "soon"].map(text);
        assert_eq!(count_if(&days, text("1/2/2026")), Some(2.0));
        assert_eq!(count_if(&days, text("14/2/2026")), Some(0.0));
        assert_eq!(count_if(&days, text("1-Feb-2026")), None);
        assert_eq!(count_if(&days, text("<>1/2/2026")), None);
        assert_eq!(count_if(&days, LiteralValue::Number(46024.0)), None);
        assert_eq!(count_if(&days, LiteralValue::Number(7.5e6)), Some(0.0));
        take_unanswered();
    }

    #[test]
    fn amounts_are_added_in_order_and_an_error_among_them_is_the_answer() {
        let number = LiteralValue::Number;
        let names = [text("a"), text("b"), text("a"), text("a"), text("c")];
        let amounts =
            [number(0.1), number(5.0), number(0.2), number(-0.3), error(ExcelErrorKind::Div)];
        let sum = |criterion: &str| {
            let [names, amounts] = [&names, &amounts].map(|c| Given::Cells(column(1, c)));
            let args = [names, Given::One(text(criterion)), amounts.clone()];
            let cells = |_| match &amounts {
                Given::Cells(cells) => Some(cells.clone()),
                _ => None,
            };
            answer("SUMIF", &args, DateSystem::Excel1900, cells, |_| true).expect("an answer")
        };
        assert_eq!(sum("a"), number(0.1 + 0.2 - 0.3));
        assert_eq!(sum("<>a"), error(ExcelErrorKind::Div));
        assert_eq!(sum("d"), number(0.0));
    }
}
