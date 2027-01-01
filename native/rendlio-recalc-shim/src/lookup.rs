//! The place `MATCH`, `VLOOKUP` and `HLOOKUP` find.
//!
//! The engine looks whether the cells are in order before it searches them in order, and says `#N/A`
//! if they are not. Excel searches all the same, and a rule counts on it: `MATCH(9.99E+307,$C:$C)` is
//! the usual way to the last number of a column. The way it takes was read off 10,250 answers over
//! cells in every order, with gaps, texts and errors among them:
//!
//! * [`rising`] halves the range. It steps down over cells of another kind, and on an equal one it
//!   goes to the last of the equal ones that follow each other;
//! * [`falling`] goes from the first cell to the first that is smaller, or that is equal.
//!
//! Numbers are equal to the last bit here, not over 15 digits, and an empty cell among those looked in
//! is never found; one looked for is 0.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`).

use std::borrow::Cow;
use std::cmp::Ordering;

use formualizer_common::{ExcelErrorKind, LiteralValue};

use crate::cells::{fold, Cells, Key};
use crate::corrections::{error, number_of, order as order_of, text_order, unanswered};
use crate::given::Given;
use crate::pattern::{units, Pattern, IN_A_CELL};

/// The longest text that can be looked for, or be a criterion, in units of UTF-16.
pub const LONGEST: usize = 255;

/// A text with one of these is looked for as a [`Pattern`].
const PATTERN: [char; 3] = ['*', '?', '~'];

/// Which way the cells are in order.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Way {
    /// They need not be: only an equal one is found.
    None,
    Rising,
    Falling,
}

/// Where `XLOOKUP` and `XMATCH` find the first of `given` in the second, counted from 0. `matching` is 0
/// for an equal one, -1 and 1 for the next smaller and larger beside it and 2 for a pattern, and `way` -1
/// to begin at the end.
pub fn newer(given: &[Given], matching: f64, way: f64) -> Result<Option<u32>, LiteralValue> {
    let (what, among) = (given[0].value(), &given[1]);
    let Some(line) = Line::of(among) else {
        return Err(error(ExcelErrorKind::Value));
    };
    if let LiteralValue::Error(_) = what {
        return Err(what);
    }
    let is_known = [-1.0, 0.0, 1.0, 2.0].contains(&matching) && [-1.0, 1.0].contains(&way);
    if !is_known || what == LiteralValue::Empty {
        return Err(unanswered("a lookup of this kind"));
    }
    let pattern = match &what {
        LiteralValue::Text(t) if matching == 2.0 => Some(Pattern::read(t)),
        _ => None,
    };
    let mut best: Option<(u32, &LiteralValue)> = None;
    for (at, v) in line.from(0) {
        if matches!(v, LiteralValue::Error(_) | LiteralValue::Empty) {
            continue;
        }
        let is_better = if let Some(pattern) = &pattern {
            matches!(v, LiteralValue::Text(t) if pattern.is_all_of(&units(t)))
        } else {
            let unsure =
                || unanswered("which of two texts with signs or accents in them comes first");
            let is_ordered = matching.abs() == 1.0;
            let beside = |a, b| {
                let order = order_of(a, b, is_ordered).ok_or_else(unsure)?;
                let is_close = order == Ordering::Equal && number_of(a) != number_of(b);
                if is_close {
                    return Err(unanswered("two numbers that differ past the fifteenth digit"));
                }
                Ok(order)
            };
            match beside(v, &what)? {
                Ordering::Equal => true,
                Ordering::Less if matching != -1.0 => false,
                Ordering::Greater if matching != 1.0 => false,
                side => match best {
                    None => is_ordered,
                    // A nearer one, and of equal ones the first.
                    Some((_, so_far)) => is_ordered && beside(v, so_far)? == side.reverse(),
                },
            }
        };
        let is_equal = best.is_some_and(|(_, so_far)| {
            pattern.is_some() || order_of(so_far, &what, false) == Some(Ordering::Equal)
        });
        if is_better && !(is_equal && way > 0.0) {
            best = Some((at, v));
        }
        if way < 0.0
            && !is_better
            && best.is_some_and(|(_, b)| order_of(b, v, false) == Some(Ordering::Equal))
        {
            best = Some((at, v));
        }
    }
    Ok(best.map(|(at, _)| at))
}

/// The cells to look in, one after the other.
pub enum Line<'a> {
    Column(&'a Cells),
    Row(&'a Cells),
    Values(&'a [LiteralValue]),
}

impl Line<'_> {
    /// `None` where it is no line.
    pub fn of(given: &Given) -> Option<Line<'_>> {
        match (given, given.size()) {
            (Given::Cells(cells), (_, 1)) => Some(Line::Column(cells)),
            (Given::Cells(cells), (1, _)) => Some(Line::Row(cells)),
            (Given::List(list), (1, _) | (_, 1)) => Some(Line::Values(&list.values)),
            _ => None,
        }
    }

    /// Those that hold something from `place` on, with the place of each.
    fn from(&self, place: u32) -> Box<dyn Iterator<Item = (u32, &LiteralValue)> + '_> {
        match self {
            Line::Column(cells) => Box::new(cells.below(place)),
            Line::Row(cells) => Box::new(cells.beside(place)),
            Line::Values(values) => Box::new((place..).zip(&values[place as usize..])),
        }
    }

    /// The text at a place, in [`units`].
    fn units_at(&self, place: u32) -> Option<Cow<'_, [u16]>> {
        match self {
            Line::Column(cells) => cells.units_at(place, 0).map(Cow::Borrowed),
            Line::Row(cells) => cells.units_at(0, place).map(Cow::Borrowed),
            Line::Values(values) => match &values[place as usize] {
                LiteralValue::Text(text) => Some(Cow::Owned(units(text))),
                _ => None,
            },
        }
    }

    fn length(&self) -> u32 {
        match self {
            Line::Column(cells) => cells.block.rows,
            Line::Row(cells) => cells.block.columns,
            Line::Values(values) => values.len() as u32,
        }
    }

    /// Where `what` stands, counted from 0, or the error that is the answer. `look` is told how many
    /// cells are looked at one after the other, and says whether there may be so many: those of a column
    /// that falls, and those a pattern is held against down to the one it finds, a long text for several.
    /// Otherwise the line is halved, or it is known what stands where in a column.
    pub fn find(
        &self,
        what: &LiteralValue,
        way: Way,
        look: impl Fn(usize) -> bool,
    ) -> Result<u32, LiteralValue> {
        let zero = LiteralValue::Number(0.0);
        let what = match what {
            LiteralValue::Error(_) => return Err(what.clone()),
            LiteralValue::Text(t) if t.encode_utf16().count() > LONGEST => {
                return Err(error(ExcelErrorKind::Value))
            }
            LiteralValue::Empty => &zero,
            other => other,
        };
        let place = match way {
            Way::None => match what {
                LiteralValue::Text(text) if text.contains(PATTERN) => {
                    let (place, looked_at) = self.like(&Pattern::read(text));
                    if !look(looked_at) {
                        return Err(error(ExcelErrorKind::Value));
                    }
                    Some(place)
                }
                _ => Some(self.equal(what)),
            },
            Way::Rising => self.rising(what),
            Way::Falling => match self {
                Line::Column(cells) if !look(cells.count()) => {
                    return Err(error(ExcelErrorKind::Value))
                }
                _ => self.falling(what),
            },
        };
        match place {
            Some(Some(i)) => Ok(i),
            Some(None) => Err(error(ExcelErrorKind::Na)),
            None => Err(unanswered("which of two texts with signs or accents in them comes first")),
        }
    }

    /// The first place with a text that is `pattern`, and how many cells were looked at for it.
    fn like(&self, pattern: &Pattern) -> (Option<u32>, usize) {
        let mut work = 0;
        let place = self.from(0).map(|(i, _)| i).find(|i| {
            let text = self.units_at(*i);
            work += text.as_ref().map_or(0, |text| pattern.work(text)).max(IN_A_CELL);
            text.is_some_and(|text| pattern.is_all_of(&text))
        });
        (place, work / IN_A_CELL)
    }

    fn equal(&self, what: &LiteralValue) -> Option<u32> {
        let is_equal = |v: &LiteralValue| match (what, v) {
            (LiteralValue::Text(a), LiteralValue::Text(b)) => units(a) == units(b),
            _ => kind(v) == kind(what) && order(v, what) == Some(Ordering::Equal),
        };
        // What stands where is known of a column, and it holds more than what is equal here.
        let key = match what {
            LiteralValue::Text(t) => Some(Key::Text(fold(t))),
            LiteralValue::Boolean(b) => Some(Key::Truth(*b)),
            other => number_of(other).map(Key::number),
        };
        match (self, key) {
            (Line::Column(cells), Some(key)) => {
                cells.places(&key).into_iter().map(|(i, _)| i).find(|i| is_equal(cells.at(*i, 0)))
            }
            _ => self.first(is_equal),
        }
    }

    fn first(&self, is_it: impl Fn(&LiteralValue) -> bool) -> Option<u32> {
        self.from(0).find(|(_, v)| is_it(v)).map(|(i, _)| i)
    }

    /// `None` where only Excel could say which of two texts comes first.
    fn rising(&self, what: &LiteralValue) -> Option<Option<u32>> {
        let is_kind = |v: &LiteralValue| kind(v) == kind(what);
        // The cells `from` to `to`, without the last.
        let (mut from, mut to, mut best) = (0, self.length(), None);
        while from < to {
            let middle = from + (to - from - 1) / 2;
            let mut below = self.from(middle).take_while(|(i, _)| *i < to);
            let Some((i, v)) = below.find(|(_, v)| is_kind(v)) else {
                to = middle;
                continue;
            };
            match order(v, what)? {
                Ordering::Greater => to = i,
                Ordering::Less => (best, from) = (Some(i), i + 1),
                Ordering::Equal => {
                    let is_equal = |(next, (j, v)): &(u32, (u32, &LiteralValue))| {
                        next == j && is_kind(v) && order(v, what) == Some(Ordering::Equal)
                    };
                    let equal = (i..).zip(self.from(i)).take_while(is_equal);
                    return Some(equal.map(|(i, _)| i).last());
                }
            }
        }
        Some(best)
    }

    fn falling(&self, what: &LiteralValue) -> Option<Option<u32>> {
        let mut best = None;
        for (i, v) in self.from(0).filter(|(_, v)| kind(v) == kind(what)) {
            match order(v, what)? {
                Ordering::Greater => best = Some(i),
                Ordering::Equal => return Some(Some(i)),
                Ordering::Less => break,
            }
        }
        Some(best)
    }
}

/// Only cells of one kind are compared. An empty one is of none, and neither is a longer text.
fn kind(v: &LiteralValue) -> u8 {
    match v {
        LiteralValue::Empty => 0,
        LiteralValue::Text(t) if t.len() > LONGEST && t.encode_utf16().count() > LONGEST => 5,
        LiteralValue::Text(_) => 2,
        LiteralValue::Boolean(_) => 3,
        LiteralValue::Error(_) => 4,
        _ => 1,
    }
}

/// The order of two values of one kind.
fn order(a: &LiteralValue, b: &LiteralValue) -> Option<Ordering> {
    match (a, b) {
        (LiteralValue::Text(a), LiteralValue::Text(b)) => text_order(a, b),
        (LiteralValue::Boolean(a), LiteralValue::Boolean(b)) => Some(a.cmp(b)),
        _ => number_of(a)?.partial_cmp(&number_of(b)?),
    }
}

#[cfg(test)]
mod tests {
    use std::cell::Cell;

    use super::*;
    use crate::cells::tests::{column, row, text};

    /// The places Excel found: what is looked for, in order rising and falling.
    #[test]
    fn cells_that_are_not_in_order_are_searched_all_the_same() {
        let of = |numbers: &[f64]| {
            column(2, &numbers.iter().map(|n| LiteralValue::Number(*n)).collect::<Vec<_>>())
        };
        let line = of(&[20.0, 45.0, 22.0, 21.0, 47.0, 49.0, 19.0, 36.0, 4.0, 11.0]);
        let find = |cells: &Cells, n: f64, way| {
            Line::Column(cells).find(&LiteralValue::Number(n), way, |_| true).ok()
        };
        for (n, rising, falling) in [
            (45.0, Some(1), None),
            (47.0, Some(4), None),
            (9.99e307, Some(9), None),
            (20.0, Some(0), Some(0)),
            (19.0, None, Some(6)),
            (3.0, None, Some(9)),
        ] {
            assert_eq!(find(&line, n, Way::Rising), rising, "{n}");
            assert_eq!(find(&line, n, Way::Falling), falling, "{n}");
        }
        assert_eq!(find(&of(&[1.0, 2.0, 2.0, 2.0, 3.0]), 2.0, Way::Rising), Some(3));
        assert_eq!(find(&of(&[3.0, 2.0, 2.0, 1.0]), 2.0, Way::Falling), Some(1));
        assert_eq!(find(&of(&[0.1 + 0.2, 0.3]), 0.3, Way::None), Some(1));
        // The cells of a column that falls are looked at one after the other, and are counted.
        let twenty = LiteralValue::Number(20.0);
        assert!(Line::Column(&line).find(&twenty, Way::Falling, |cells| cells < 10).is_err());
    }

    #[test]
    fn cells_of_another_kind_are_stepped_over() {
        let number = LiteralValue::Number;
        let cells = column(
            1,
            &[
                text("Head"),
                number(5.0),
                LiteralValue::Empty,
                text("x"),
                number(9.0),
                LiteralValue::Empty,
            ],
        );
        let find = |what: &LiteralValue, way| Line::Column(&cells).find(what, way, |_| true);
        assert_eq!(find(&number(1e300), Way::Rising), Ok(4));
        assert_eq!(find(&text("zzz"), Way::Rising), Ok(3));
        assert_eq!(find(&text("HEAD"), Way::None), Ok(0));
        assert_eq!(find(&text("h*"), Way::None), Ok(0));
        assert_eq!(find(&LiteralValue::Empty, Way::None), Err(error(ExcelErrorKind::Na)));
        let long = text(&"x".repeat(LONGEST + 1));
        assert_eq!(find(&long, Way::None), Err(error(ExcelErrorKind::Value)));
    }

    /// The same values down a column, along a row and in a list. A pattern looks at them down to the one
    /// it finds, and at the long one as at five.
    #[test]
    fn a_pattern_is_looked_for_in_a_column_a_row_and_a_list() {
        let long = "y".repeat(480);
        let values = [text("x"), LiteralValue::Number(7.0), text(&long), text("Ab"), text("abc")];
        let cells = [column(1, &values), row(&values)];
        for line in [Line::Column(&cells[0]), Line::Row(&cells[1]), Line::Values(&values)] {
            for (what, place, expected) in [
                ("a*", Ok(3), 4),
                ("*B*", Ok(3), 8),
                ("?b?", Ok(4), 5),
                ("*z*", Err(error(ExcelErrorKind::Na)), 9),
            ] {
                let looked_at = Cell::new(0);
                let look = |cells| {
                    looked_at.set(cells);
                    true
                };
                assert_eq!(line.find(&text(what), Way::None, look), place, "{what}");
                assert_eq!(looked_at.get(), expected, "{what}");
            }
            assert!(line.find(&text("a*"), Way::None, |_| false).is_err());
        }
    }
}
