//! `COUNTIF`, `COUNTIFS`, `SUMIF` and `SUMIFS`, asked so that the engine answers like Excel.
//!
//! The engine counts; what it counts otherwise than Excel is asked for in another way:
//!
//! * a number counts the texts that show it too, `7` the cells `7`, `"7"` and `"007"`. The engine is
//!   asked for the numbers, and [`Used`] knows where such texts stand;
//! * a text with a space at an end counts the texts with the same space. The engine cuts it off;
//! * `TRUE`, `#N/A` and their like count the cells that hold them, and no text;
//! * numbers are equal, and one above the other, by their first 15 digits;
//! * a pattern is for texts: `1?` does not count the number 12, nor `t*` the value TRUE;
//! * `<>` counts every cell the criterion without it does not;
//! * an empty criterion cell is the number 0;
//! * past the last used row a cell is empty, and the engine reads it as 0 there. The ranges are cut
//!   to the used part of their sheets, and the empty cells that were cut off counted.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`).

use std::cell::Cell;

use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::ASTNode;

use crate::cells::{fold, is_aside, Block, Key, Used};
use crate::corrections::{call, first_digits, literal};
use crate::reading::{could_be, read, Reading};

/// How many separate places of a range one criterion may meet that the engine cannot find, where
/// each of them is a question of its own.
const MAX_PLACES: usize = 500;

/// How many questions one call may come to: with every `<>` beside another they double.
const MAX_STEPS: u32 = 4_000;

/// Why there is no count: the engine failed, or Excel reads the criterion in a way nobody here can.
pub enum Uncounted {
    Engine(ExcelError),
    Unanswered(&'static str),
}

impl From<ExcelError> for Uncounted {
    fn from(e: ExcelError) -> Self {
        Uncounted::Engine(e)
    }
}

/// What one criterion asks of a cell.
#[derive(Clone, Debug, PartialEq)]
enum Wanted {
    /// Equal to this, which [`Used`] may have to find.
    Is(Key),
    /// What the engine is asked with, whatever it finds.
    Engine(LiteralValue),
    /// A number equal to this one, and no text that shows it.
    Number(f64),
    /// A number and a sign before it.
    Order(&'static str, f64),
    /// Any number.
    Numbers,
    /// A text with `*` or `?` in it.
    Pattern(String),
    /// Nothing in it, or an empty text.
    Blank,
    /// Nothing in it at all.
    Nothing,
    Not(Box<Wanted>),
}

/// The value and the criterion of one pair.
type Condition = (Block, Wanted);

/// Where the questions go.
pub struct Counter<'a, 'u> {
    pub ask: &'a dyn Fn(&ASTNode) -> Result<LiteralValue, ExcelError>,
    pub used: &'a dyn Fn(Option<&str>) -> &'u Used,
    pub dates: DateSystem,
    /// How many questions one call has come to.
    pub steps: Cell<u32>,
}

/// `Err` holds the error that is the answer.
type Total = Result<f64, LiteralValue>;

impl<'u> Counter<'_, 'u> {
    fn on(&self, block: &Block) -> &'u Used {
        (self.used)(block.sheet.as_deref())
    }

    /// `name(args)`, the ranges being references and the criteria values.
    pub fn answer(&self, name: &str, args: &[ASTNode]) -> Result<Option<LiteralValue>, Uncounted> {
        use formualizer_parse::parser::ASTNodeType::Literal;
        let block = |at: usize| args.get(at).and_then(Block::of);
        let (sum, pairs) = match name {
            "SUMIF" => (block(2).or_else(|| block(0)), &args[..args.len().min(2)]),
            "SUMIFS" => (block(0), &args[args.len().min(1)..]),
            _ => (None, args),
        };
        if name.starts_with("SUM") && sum.is_none() || pairs.is_empty() || pairs.len() % 2 == 1 {
            return Ok(None);
        }
        let mut conditions = Vec::new();
        for pair in pairs.chunks(2) {
            let (Some(range), Literal(criterion)) = (Block::of(&pair[0]), &pair[1].node_type)
            else {
                return Ok(None);
            };
            conditions.push((range, self.wanted(criterion)?));
        }
        let (rows, columns) = (conditions[0].0.rows, conditions[0].0.columns);
        let sum = match name {
            // `SUMIF` sums as many cells as it looks at, from the first one on.
            "SUMIF" => sum.map(|s| s.part((0, 0), (rows, columns))),
            _ => sum,
        };
        let sizes = conditions.iter().map(|(range, _)| range).chain(&sum);
        if !sizes.into_iter().all(|b| (b.rows, b.columns) == (rows, columns)) {
            return Ok(Some(LiteralValue::Error(ExcelError::new(ExcelErrorKind::Value))));
        }
        let total = self.total(sum.as_ref(), &conditions, u64::from(rows) * u64::from(columns))?;
        Ok(Some(total.map_or_else(|error| error, LiteralValue::Number)))
    }

    fn wanted(&self, v: &LiteralValue) -> Result<Wanted, Uncounted> {
        let text = match v {
            LiteralValue::Empty => return Ok(Wanted::Is(Key::number(0.0))),
            LiteralValue::Boolean(b) => return Ok(Wanted::Is(Key::Truth(*b))),
            LiteralValue::Error(e) => return Ok(Wanted::Is(Key::Error(e.kind))),
            LiteralValue::Text(t) => t.as_str(),
            other => {
                let n = other.as_serial_number();
                return n.map(|n| Wanted::Is(Key::number(n))).ok_or(Uncounted::Unanswered(
                    "a criterion that is neither a number nor a text",
                ));
            }
        };
        let (sign, rest) = ["<>", ">=", "<=", ">", "<", "="]
            .into_iter()
            .find_map(|sign| text.strip_prefix(sign).map(|rest| (sign, rest)))
            .unwrap_or(("", text));
        match sign {
            "" if rest.is_empty() => Ok(Wanted::Blank),
            "" | "=" => self.equal(rest),
            "<>" => Ok(Wanted::Not(Box::new(self.equal(rest)?))),
            _ if rest.is_empty() => Ok(Wanted::Engine(v.clone())),
            _ => match read(rest, self.dates) {
                Reading::Number(n) => Ok(Wanted::Order(sign, first_digits(n))),
                Reading::Unsure => Err(Uncounted::Unanswered(READ_BY_EXCEL)),
                Reading::No => Err(Uncounted::Unanswered("a criterion that orders texts")),
            },
        }
    }

    /// What a criterion without a sign, or with `=`, asks for.
    fn equal(&self, rest: &str) -> Result<Wanted, Uncounted> {
        if rest.is_empty() {
            return Ok(Wanted::Nothing);
        }
        if let Some(kind) = error_named(rest) {
            return Ok(Wanted::Is(Key::Error(kind)));
        }
        for truth in [true, false] {
            if rest.eq_ignore_ascii_case(if truth { "TRUE" } else { "FALSE" }) {
                return Ok(Wanted::Is(Key::Truth(truth)));
            }
        }
        match read(rest, self.dates) {
            Reading::Number(n) => return Ok(Wanted::Is(Key::number(n))),
            Reading::Unsure => return Err(Uncounted::Unanswered(READ_BY_EXCEL)),
            Reading::No => {}
        }
        if rest.contains(['*', '?', '~']) {
            // The engine reads `~` and `\` in a pattern in its own way, and cuts it at its ends.
            return if rest.contains(['~', '\\']) || rest.trim() != rest {
                Err(Uncounted::Unanswered("a criterion with a pattern of this kind"))
            } else {
                Ok(Wanted::Pattern(rest.to_string()))
            };
        }
        Ok(Wanted::Is(Key::Text(fold(rest))))
    }

    /// How many of the `cells` places meet every condition, or what `sum` holds there.
    fn total(
        &self,
        sum: Option<&Block>,
        conditions: &[Condition],
        cells: u64,
    ) -> Result<Total, Uncounted> {
        self.steps.set(self.steps.get() + 1);
        if self.steps.get() > MAX_STEPS {
            return Err(Uncounted::Unanswered("so many criteria at once"));
        }
        if conditions.is_empty() {
            let Some(sum) = sum else {
                return Ok(Ok(cells as f64));
            };
            let (rows, columns) = self.on(sum).part_of(sum);
            if rows == 0 || columns == 0 {
                return Ok(Ok(0.0));
            }
            return self.number(&call("SUM", vec![sum.part((0, 0), (rows, columns)).range()]));
        }
        let but = |k: usize| -> Vec<Condition> {
            let others = conditions.iter().enumerate().filter(|(i, _)| *i != k);
            others.map(|(_, c)| c.clone()).collect()
        };
        let with = |k: usize, wanted: Wanted| -> Vec<Condition> {
            let mut all = conditions.to_vec();
            all[k].1 = wanted;
            all
        };
        for (k, (range, wanted)) in conditions.iter().enumerate() {
            match wanted {
                Wanted::Not(inner) => {
                    if sum.is_some() {
                        // The rest of two sums is not the sum of the rest, to the last digit.
                        return match self.not_equal(range, inner) {
                            Some(v) => self.total(sum, &with(k, Wanted::Engine(v)), cells),
                            None => Err(Uncounted::Unanswered("a sum over a criterion with <>")),
                        };
                    }
                    let all = self.total(None, &but(k), cells)?;
                    let equal = match inner.as_ref() {
                        // `<>7` leaves out the number and not the texts that show it.
                        Wanted::Is(Key::Number(bits)) => {
                            with(k, Wanted::Number(f64::from_bits(*bits)))
                        }
                        inner => with(k, inner.clone()),
                    };
                    let these = self.total(None, &equal, cells)?;
                    return Ok(all.and_then(|all| these.map(|these| all - these)));
                }
                Wanted::Is(key) => {
                    let places = self.on(range).find(range, key);
                    let asked = self.of_engine(range, key)?;
                    if places.is_empty() {
                        return match asked {
                            Some(asked) => self.total(sum, &with(k, asked), cells),
                            None => Ok(Ok(0.0)),
                        };
                    }
                    let others = but(k);
                    if places.len() > MAX_PLACES && (sum.is_some() || !others.is_empty()) {
                        return Err(Uncounted::Unanswered("a criterion that very many cells meet"));
                    }
                    let mut total = match asked {
                        Some(asked) => self.total(sum, &with(k, asked), cells)?,
                        None => Ok(0.0),
                    };
                    for run in places {
                        let here = |b: &Block| b.part((run.down, run.across), (run.rows, 1));
                        let others: Vec<_> =
                            others.iter().map(|(b, w)| (here(b), w.clone())).collect();
                        let sum = sum.map(here);
                        let more = self.total(sum.as_ref(), &others, u64::from(run.rows))?;
                        total = total.and_then(|total| more.map(|more| total + more));
                    }
                    return Ok(total);
                }
                Wanted::Nothing => {
                    if sum.is_some() || conditions.len() > 1 {
                        return self.nothing_among(sum, conditions, k, cells);
                    }
                    let (rows, columns) = self.on(range).part_of(range);
                    if rows == 0 || columns == 0 {
                        return Ok(Ok(cells as f64));
                    }
                    let used = range.part((0, 0), (rows, columns)).range();
                    let filled = self.number(&call("COUNTA", vec![used]))?;
                    return Ok(filled.map(|filled| cells as f64 - filled));
                }
                Wanted::Pattern(pattern) if pattern.chars().all(|c| c == '*') => {
                    // Any text at all. The engine counts what is no text as well.
                    let some =
                        self.total(sum, &with(k, Wanted::Pattern("?*".to_string())), cells)?;
                    let empty = Key::Text(String::new());
                    if self.on(range).find(range, &empty).is_empty() {
                        return Ok(some);
                    }
                    let none = self.total(sum, &with(k, Wanted::Is(empty)), cells)?;
                    return Ok(some.and_then(|some| none.map(|none| some + none)));
                }
                Wanted::Pattern(pattern) => {
                    // `?` is one unit to Excel, and one character to the engine.
                    let counts = pattern.contains('?') && pattern.replace('*', "") != "?";
                    if (counts || pattern == "?") && self.on(range).has_wide(range) {
                        return Err(Uncounted::Unanswered(
                            "a pattern with ? over texts with emoji",
                        ));
                    }
                    let matches = Wanted::Engine(LiteralValue::Text(pattern.clone()));
                    let all = with(k, matches);
                    if !may_be_shown(pattern) || self.has_texts_only(range)? {
                        return self.total(sum, &all, cells);
                    }
                    if sum.is_some() {
                        return Err(Uncounted::Unanswered(
                            "a sum over a pattern that numbers show",
                        ));
                    }
                    // The engine reads a number and a truth value as they are shown.
                    let mut total = self.total(None, &all, cells)?;
                    let truth = |b| Wanted::Is(Key::Truth(b));
                    for other in [Wanted::Numbers, truth(true), truth(false)] {
                        let mut both = all.clone();
                        both.push((range.clone(), other));
                        let more = self.total(None, &both, cells)?;
                        total = total.and_then(|total| more.map(|more| total - more));
                    }
                    return Ok(total);
                }
                Wanted::Blank
                | Wanted::Engine(_)
                | Wanted::Number(_)
                | Wanted::Order(..)
                | Wanted::Numbers => {}
            }
        }
        self.by_engine(sum, conditions, cells)
    }

    /// `=` beside other criteria: what is blank, less the empty texts among it.
    fn nothing_among(
        &self,
        sum: Option<&Block>,
        conditions: &[Condition],
        k: usize,
        cells: u64,
    ) -> Result<Total, Uncounted> {
        if sum.is_some() {
            return Err(Uncounted::Unanswered("a sum over a criterion for empty cells"));
        }
        let with = |wanted: Wanted| {
            let mut all = conditions.to_vec();
            all[k].1 = wanted;
            self.total(None, &all, cells)
        };
        let blank = with(Wanted::Blank)?;
        let texts = with(Wanted::Is(Key::Text(String::new())))?;
        Ok(blank.and_then(|blank| texts.map(|texts| blank - texts)))
    }

    /// Whether the used part of `range` holds texts and nothing else a pattern could meet.
    fn has_texts_only(&self, range: &Block) -> Result<bool, Uncounted> {
        let used = self.on(range);
        let (rows, columns) = used.part_of(range);
        if rows == 0 || columns == 0 {
            return Ok(true);
        }
        let numbers =
            self.number(&call("COUNT", vec![range.part((0, 0), (rows, columns)).range()]))?;
        Ok(numbers == Ok(0.0) && !used.has_truth(range))
    }

    /// The engine's criterion for an equal value, where it has one.
    fn of_engine(&self, range: &Block, key: &Key) -> Result<Option<Wanted>, Uncounted> {
        match key {
            Key::Number(bits) => {
                let n = f64::from_bits(*bits);
                let used = self.on(range);
                if used.unsure(range).any(|text| could_be(text, n)) {
                    return Err(Uncounted::Unanswered(
                        "a number to count among texts that Excel may read as a date or an amount",
                    ));
                }
                Ok(Some(Wanted::Number(n)))
            }
            Key::Text(text) if !is_aside(text) => {
                Ok(Some(Wanted::Engine(LiteralValue::Text(text.clone()))))
            }
            _ => Ok(None),
        }
    }

    /// The engine's criterion for every value but one, where it reads it as Excel does.
    fn not_equal(&self, range: &Block, but: &Wanted) -> Option<LiteralValue> {
        match but {
            Wanted::Is(key @ Key::Text(text)) if !is_aside(text) => {
                let used = self.on(range);
                let is_whole = used.part_of(range) == (range.rows, range.columns);
                (is_whole && !used.has_error(range) && used.find(range, key).is_empty())
                    .then(|| LiteralValue::Text(format!("<>{text}")))
            }
            _ => None,
        }
    }

    /// Conditions the engine reads as Excel does, over the used part of their ranges.
    fn by_engine(
        &self,
        sum: Option<&Block>,
        conditions: &[Condition],
        cells: u64,
    ) -> Result<Total, Uncounted> {
        let part = |b: &Block| self.on(b).part_of(b);
        let least = |parts: &mut dyn Iterator<Item = (u32, u32)>| {
            parts.reduce(|a, b| (a.0.min(b.0), a.1.min(b.1)))
        };
        let is_blank = |c: &&Condition| c.1 == Wanted::Blank;
        // An empty cell meets no other criterion, so nothing is lost past the used part of one.
        let filled = least(&mut conditions.iter().filter(|c| !is_blank(c)).map(|c| part(&c.0)));
        let blank = least(&mut conditions.iter().filter(is_blank).map(|c| part(&c.0)));
        let (keep, more) = match (filled, blank) {
            (Some(keep), None) => (keep, 0),
            (Some(keep), Some(blank)) if blank.0 >= keep.0 && blank.1 >= keep.1 => (keep, 0),
            (None, Some(keep)) if conditions.len() == 1 && sum.is_none() => {
                (keep, cells - u64::from(keep.0) * u64::from(keep.1))
            }
            (None, Some(keep)) if u64::from(keep.0) * u64::from(keep.1) == cells => (keep, 0),
            (None, Some(keep))
                if sum.is_some_and(|s| part(s).0 <= keep.0 && part(s).1 <= keep.1) =>
            {
                (keep, 0)
            }
            _ => {
                return Err(Uncounted::Unanswered(
                    "a criterion that the empty cells below the last used row meet",
                ))
            }
        };
        if keep.0 == 0 || keep.1 == 0 {
            return Ok(Ok(more as f64));
        }
        let cut = |b: &Block| b.part((0, 0), keep).range();
        let mut args = Vec::new();
        for (range, wanted) in conditions {
            let used = self.on(range);
            let criteria = match wanted {
                Wanted::Engine(v) => vec![v.clone()],
                Wanted::Blank => vec![LiteralValue::Text(String::new())],
                // Of several cells the engine takes the numbers, and of one alone what it can make
                // a number of: TRUE and nothing at all.
                _ if keep == (1, 1)
                    && self.number(&call("COUNT", vec![cut(range)]))? != Ok(1.0) =>
                {
                    return Ok(Ok(0.0));
                }
                numbers => said(numbers, used.has_long(range)),
            };
            for criterion in criteria {
                args.push(cut(range));
                args.push(literal(criterion));
            }
        }
        let name = match (sum, args.len() / 2) {
            (None, 1) => "COUNTIF",
            (None, _) => "COUNTIFS",
            (Some(sum), 1) => {
                args.push(cut(sum));
                "SUMIF"
            }
            (Some(sum), _) => {
                args.insert(0, cut(sum));
                "SUMIFS"
            }
        };
        Ok(self.number(&call(name, args))?.map(|n| n + more as f64))
    }

    fn number(&self, question: &ASTNode) -> Result<Total, Uncounted> {
        let answer = (self.ask)(question)?;
        Ok(match &answer {
            LiteralValue::Error(_) => Err(answer),
            other => Ok(other.as_serial_number().unwrap_or(0.0)),
        })
    }
}

/// A condition for numbers as the criteria the engine is asked with. `is_long` says that there may be numbers
/// of more than 15 digits to compare it with.
fn said(wanted: &Wanted, is_long: bool) -> Vec<LiteralValue> {
    let order = |sign: &str, n: f64| LiteralValue::Text(format!("{sign}{n}"));
    match wanted {
        Wanted::Number(n) if is_long && *n != 0.0 => {
            let (low, high) = digits_of(*n);
            vec![order(">=", low), order("<=", high)]
        }
        Wanted::Number(n) => vec![LiteralValue::Number(*n)],
        Wanted::Order(sign, n) if is_long && *n != 0.0 => {
            let (low, high) = digits_of(*n);
            vec![order(sign, if matches!(*sign, ">" | "<=") { high } else { low })]
        }
        Wanted::Order(sign, n) => vec![order(sign, *n)],
        _ => vec![order(">=", f64::MIN)],
    }
}

/// The lowest and the highest number with the first 15 digits of `n`.
fn digits_of(n: f64) -> (f64, f64) {
    let half = 0.5 * 10f64.powi(n.abs().log10().floor() as i32 - 14);
    let edge = |from: f64, out: fn(f64) -> f64, back: fn(f64) -> f64| {
        let mut at = from;
        while first_digits(at) != n {
            at = back(at);
        }
        while first_digits(out(at)) == n {
            at = out(at);
        }
        at
    };
    (edge(n - half, f64::next_down, f64::next_up), edge(n + half, f64::next_up, f64::next_down))
}

/// Whether a number or a truth value can be shown as something the pattern meets.
fn may_be_shown(pattern: &str) -> bool {
    let has_only = |letters: &str| {
        pattern.chars().all(|c| "*?".contains(c) || letters.contains(c.to_ascii_lowercase()))
    };
    has_only("0123456789.+-e") || has_only("truefals")
}

const READ_BY_EXCEL: &str = "a criterion that Excel may read as a date or an amount";

fn error_named(text: &str) -> Option<ExcelErrorKind> {
    use ExcelErrorKind::{Div, Na, Name, Null, Num, Ref, Value};
    [Null, Div, Value, Ref, Name, Num, Na]
        .into_iter()
        .find(|kind| kind.to_string().eq_ignore_ascii_case(text))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn wanted(text: &str) -> Result<Wanted, &'static str> {
        let used = Used::default();
        let ask = |_: &ASTNode| Ok(LiteralValue::Empty);
        let counter = Counter {
            ask: &ask,
            used: &|_| &used,
            dates: DateSystem::Excel1900,
            steps: Cell::new(0),
        };
        counter.wanted(&LiteralValue::Text(text.to_string())).map_err(|why| match why {
            Uncounted::Unanswered(why) => why,
            Uncounted::Engine(_) => "the engine",
        })
    }

    #[test]
    fn a_criterion_is_read_as_excel_reads_it() {
        let is = |key| Ok(Wanted::Is(key));
        let not = |key| Ok(Wanted::Not(Box::new(Wanted::Is(key))));
        for (text, expected) in [
            ("5", is(Key::number(5.0))),
            ("= 5", is(Key::number(5.0))),
            ("5%", is(Key::number(0.05))),
            ("Open", is(Key::Text("open".to_string()))),
            ("=Smith ", is(Key::Text("smith ".to_string()))),
            ("Straße", is(Key::Text("strasse".to_string()))),
            ("-", is(Key::Text("-".to_string()))),
            ("true", is(Key::Truth(true))),
            ("#n/a", is(Key::Error(ExcelErrorKind::Na))),
            ("<>open", not(Key::Text("open".to_string()))),
            ("<>5", not(Key::number(5.0))),
            ("<>", Ok(Wanted::Not(Box::new(Wanted::Nothing)))),
            ("=", Ok(Wanted::Nothing)),
            ("", Ok(Wanted::Blank)),
            ("op*", Ok(Wanted::Pattern("op*".to_string()))),
            (">=5", Ok(Wanted::Order(">=", 5.0))),
            ("> 3", Ok(Wanted::Order(">", 3.0))),
        ] {
            assert_eq!(wanted(text), expected, "{text}");
        }
        for text in ["1,000", "15 Jan 2026", ">=1/2/2026", ">b", "x~*y", "a\\b*", "op* "] {
            assert!(wanted(text).is_err(), "{text}");
        }
    }

    #[test]
    fn a_number_stands_for_all_that_begin_with_its_digits() {
        let (low, high) = digits_of(0.3);
        assert!(low < 0.3 && 0.3 < high && first_digits(low) == 0.3 && first_digits(high) == 0.3);
        assert!(first_digits(low.next_down()) != 0.3 && first_digits(high.next_up()) != 0.3);
        assert!(0.1 + 0.2 <= high);
        for n in [1.0, -1.0, 1e15, 0.001, 123456789012345.0, 1e-300, 1e300] {
            let (low, high) = digits_of(n);
            assert!(low <= n && n <= high && first_digits(low) == n && first_digits(high) == n);
        }
        let shown = |wanted: &Wanted, is_long| -> Vec<String> {
            said(wanted, is_long).iter().map(|v| v.to_string()).collect()
        };
        assert_eq!(shown(&Wanted::Order("<", 0.3), false), ["<0.3"]);
        assert_eq!(shown(&Wanted::Order(">", 0.3), true), [format!(">{high}")]);
        assert_eq!(shown(&Wanted::Order("<", 0.3), true), [format!("<{low}")]);
        assert_eq!(said(&Wanted::Number(0.3), true).len(), 2);
    }

    #[test]
    fn a_pattern_meets_what_a_number_shows_or_never_does() {
        for pattern in ["*", "?*", "1?", "*2*", "-*", "t*", "*E*"] {
            assert!(may_be_shown(pattern), "{pattern}");
        }
        for pattern in ["op*", "*x*", "Q1*", "* *", "true 1*"] {
            assert!(!may_be_shown(pattern), "{pattern}");
        }
    }
}
