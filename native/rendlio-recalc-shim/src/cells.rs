//! A rectangle of cells, and what stands in it.
//!
//! The values are the engine's. A column is read off it when a rule first asks for a cell of it, and
//! kept: a rule asks for the same cells again for every cell it covers. Where the cells themselves are
//! calculated ([`crate::calculate`]), a column begins with what the file states and gets each result as
//! it comes ([`Book::fill`]).

use std::collections::{BTreeMap, HashMap, HashSet};
use std::sync::{Arc, OnceLock};

use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::corrections::{first_digits, number_of};
use crate::pattern::units;
use crate::reading::{read, Reading};
use crate::reanchor::{MAX_COL, MAX_ROW};

/// The cells of one reference, where the rule reads it.
#[derive(Clone, Debug, PartialEq)]
pub struct Block {
    pub sheet: Option<String>,
    pub top: u32,
    pub left: u32,
    pub rows: u32,
    pub columns: u32,
    /// Whether it is written as one cell and not as a range, `A1` and not `A1:A1`.
    pub is_cell: bool,
}

impl Block {
    pub fn of(reference: &ReferenceType) -> Option<Block> {
        match reference {
            ReferenceType::Cell { sheet, row, col, .. } => Some(Block {
                sheet: sheet.clone(),
                top: *row,
                left: *col,
                rows: 1,
                columns: 1,
                is_cell: true,
            }),
            ReferenceType::Range { sheet, start_row, start_col, end_row, end_col, .. } => {
                let (top, bottom) = (start_row.unwrap_or(1), end_row.unwrap_or(MAX_ROW as u32));
                let (left, right) = (start_col.unwrap_or(1), end_col.unwrap_or(MAX_COL as u32));
                Some(Block {
                    sheet: sheet.clone(),
                    top: top.min(bottom),
                    left: left.min(right),
                    rows: top.abs_diff(bottom) + 1,
                    columns: left.abs_diff(right) + 1,
                    is_cell: false,
                })
            }
            _ => None,
        }
    }

    /// The part that begins `down` and `across` from the corner.
    pub fn part(&self, (down, across): (u32, u32), (rows, columns): (u32, u32)) -> Block {
        Block {
            sheet: self.sheet.clone(),
            top: self.top + down,
            left: self.left + across,
            rows,
            columns,
            is_cell: (rows, columns) == (1, 1),
        }
    }

    pub fn is_one(&self) -> bool {
        (self.rows, self.columns) == (1, 1)
    }

    pub fn count(&self) -> u64 {
        u64::from(self.rows) * u64::from(self.columns)
    }

    /// The reference again. Where it is all of a column or a row it names no end, and the engine
    /// goes no further than the sheet is used.
    pub fn node(&self) -> ASTNode {
        let sheet = self.sheet.clone();
        let reference = if self.is_cell {
            let (row, col) = (self.top, self.left);
            ReferenceType::Cell { sheet, row, col, row_abs: true, col_abs: true }
        } else {
            let axis = |from: u32, count: u32, all: i64| {
                if i64::from(count) == all {
                    (None, None)
                } else {
                    (Some(from), Some(from + (count - 1)))
                }
            };
            let (start_row, end_row) = axis(self.top, self.rows, MAX_ROW);
            let (start_col, end_col) = match start_row {
                None => (Some(self.left), Some(self.left + (self.columns - 1))),
                Some(_) => axis(self.left, self.columns, MAX_COL),
            };
            ReferenceType::Range {
                sheet,
                start_row,
                start_col,
                end_row,
                end_col,
                start_row_abs: true,
                start_col_abs: true,
                end_row_abs: true,
                end_col_abs: true,
            }
        };
        ASTNode::new(ASTNodeType::Reference { original: String::new(), reference }, None)
    }
}

/// What a cell can be equal to.
#[derive(Clone, Debug, Hash, PartialEq, Eq)]
pub enum Key {
    /// A number, or a text that shows it, by the bits of its first 15 digits.
    Number(u64),
    Text(String),
    Truth(bool),
    Error(ExcelErrorKind),
}

impl Key {
    pub fn number(n: f64) -> Key {
        Key::Number((first_digits(n) + 0.0).to_bits())
    }
}

/// A text as Excel compares it for equality.
pub fn fold(text: &str) -> String {
    text.to_lowercase().replace('ß', "ss").replace('ς', "σ")
}

/// A text in [`units`], and nothing for another value.
fn units_of(value: &LiteralValue) -> Option<Vec<u16>> {
    match value {
        LiteralValue::Text(text) => Some(units(text)),
        _ => None,
    }
}

/// What stands in a cell without anything in it.
static NOTHING: LiteralValue = LiteralValue::Empty;

/// The cells of one column that hold something, from the first row on.
pub struct Column {
    rows: Vec<u32>,
    cells: Vec<LiteralValue>,
    dates: DateSystem,
    places: OnceLock<Places>,
    has_odd: OnceLock<bool>,
    /// The texts in [`units`], once a pattern was held against one of them.
    units: OnceLock<Vec<Option<Vec<u16>>>>,
}

/// Where the values of a column stand, by row and in order.
#[derive(Default)]
struct Places {
    of: HashMap<Key, Vec<u32>>,
    /// The texts that only Excel can say a number for.
    unsure: Vec<u32>,
}

impl Places {
    fn keep(&mut self, row: u32, value: &LiteralValue, dates: DateSystem) {
        // Nearly always the last one.
        fn put(rows: &mut Vec<u32>, row: u32) {
            let place = match rows.last() {
                Some(last) if *last > row => rows.partition_point(|r| *r < row),
                _ => rows.len(),
            };
            rows.insert(place, row);
        }
        let mut keep = |key| put(self.of.entry(key).or_default(), row);
        match value {
            LiteralValue::Empty => {}
            LiteralValue::Boolean(b) => keep(Key::Truth(*b)),
            LiteralValue::Error(e) => keep(Key::Error(e.kind)),
            LiteralValue::Text(text) => {
                keep(Key::Text(fold(text)));
                match read(text, dates) {
                    Reading::Number(n) => keep(Key::number(n)),
                    Reading::Unsure => put(&mut self.unsure, row),
                    Reading::No => {}
                }
            }
            other => {
                if let Some(n) = number_of(other) {
                    keep(Key::number(n));
                }
            }
        }
    }
}

impl Column {
    /// `rows` in order, and what stands in each.
    pub fn new(rows: Vec<u32>, cells: Vec<LiteralValue>, dates: DateSystem) -> Column {
        let (places, has_odd, units) = (OnceLock::new(), OnceLock::new(), OnceLock::new());
        Column { rows, cells, dates, places, has_odd, units }
    }

    /// Where a row stands among those that hold something.
    fn place(&self, row: u32) -> Option<usize> {
        // Most columns have no gap, and then it stands where it would without one.
        let guess = self.rows.first().map_or(0, |first| row.wrapping_sub(*first) as usize);
        match self.rows.get(guess) {
            Some(there) if *there == row => Some(guess),
            _ => self.rows.binary_search(&row).ok(),
        }
    }

    fn at(&self, row: u32) -> &LiteralValue {
        self.place(row).map_or(&NOTHING, |i| &self.cells[i])
    }

    fn units_at(&self, row: u32) -> Option<&[u16]> {
        let all = self.units.get_or_init(|| self.cells.iter().map(units_of).collect());
        all[self.place(row)?].as_deref()
    }

    /// The rows from `top` to `last` that hold something, with what they hold.
    fn within(&self, top: u32, last: u32) -> impl Iterator<Item = (u32, &LiteralValue)> {
        let from = self.rows.partition_point(|r| *r < top);
        let to = self.rows.partition_point(|r| *r <= last);
        self.rows[from..to].iter().copied().zip(&self.cells[from..to])
    }

    fn places(&self) -> &Places {
        self.places.get_or_init(|| {
            let mut places = Places::default();
            for (row, value) in self.rows.iter().zip(&self.cells) {
                places.keep(*row, value, self.dates);
            }
            places
        })
    }

    /// The result of the formula in `row`, which held nothing until now.
    fn fill(&mut self, row: u32, value: LiteralValue) {
        let Ok(place) = self.rows.binary_search(&row) else {
            return;
        };
        if let Some(places) = self.places.get_mut() {
            places.keep(row, &value, self.dates);
        }
        if self.has_odd.get() == Some(&false) {
            self.has_odd = OnceLock::new();
        }
        if let Some(units) = self.units.get_mut() {
            units[place] = units_of(&value);
        }
        self.cells[place] = value;
    }

    /// Whether it holds a truth value or a text with a digit in it.
    fn has_odd(&self) -> bool {
        *self.has_odd.get_or_init(|| {
            self.cells.iter().any(|v| match v {
                LiteralValue::Boolean(_) => true,
                LiteralValue::Text(t) => t.bytes().any(|b| b.is_ascii_digit()),
                _ => false,
            })
        })
    }
}

/// The rows of a column that hold something, and the column once it was read.
type Kept = (Vec<u32>, OnceLock<Arc<Column>>);

/// Where a workbook holds something: sheet by sheet, column by column, and the column once a rule has
/// asked for it.
pub struct Book {
    sheets: Vec<BTreeMap<u32, Kept>>,
    dates: DateSystem,
    /// What `SUBTOTAL` passes over, sheet by sheet.
    pub passed: Vec<Passed>,
}

/// The cells of a sheet that a subtotal does not count.
#[derive(Clone, Debug, Default)]
pub struct Passed {
    pub hidden_rows: HashSet<u32>,
    /// Whether a filter hides rows of the sheet, or of a table on it. Then every subtotal passes over
    /// the hidden rows, and all of them, and else only the kind that is asked to.
    pub is_filtered: bool,
    /// The cells with a subtotal in their formula, by row and column.
    pub subtotals: HashSet<(u32, u32)>,
}

impl Book {
    /// The cells of each sheet that hold something, by row and column.
    pub fn new(sheets: Vec<Vec<(u32, u32)>>, dates: DateSystem) -> Book {
        let by_column = |cells: Vec<(u32, u32)>| {
            let mut columns = BTreeMap::<u32, Kept>::new();
            for (row, column) in cells {
                columns.entry(column).or_default().0.push(row);
            }
            for (rows, _) in columns.values_mut() {
                // Files hold their rows in order, and nothing obliges a caller to.
                rows.sort_unstable();
                rows.dedup();
            }
            columns
        };
        Book { sheets: sheets.into_iter().map(by_column).collect(), dates, passed: Vec::new() }
    }

    /// The cells of each sheet with what they hold, and `LiteralValue::Empty` for a formula that has no
    /// result yet.
    pub fn of(sheets: Vec<Vec<(u32, u32, LiteralValue)>>, dates: DateSystem) -> Book {
        let by_column = |cells: Vec<(u32, u32, LiteralValue)>| {
            let mut columns = BTreeMap::<u32, BTreeMap<u32, LiteralValue>>::new();
            for (row, column, value) in cells {
                columns.entry(column).or_default().insert(row, value);
            }
            let kept = columns.into_iter().map(|(column, cells)| {
                let (rows, values): (Vec<_>, Vec<_>) = cells.into_iter().unzip();
                let read = OnceLock::from(Arc::new(Column::new(rows.clone(), values, dates)));
                (column, (rows, read))
            });
            kept.collect()
        };
        Book { sheets: sheets.into_iter().map(by_column).collect(), dates, passed: Vec::new() }
    }

    /// Puts a result where its formula stands. Nobody may hold cells of the column while it changes.
    pub fn fill(&mut self, sheet: usize, row: u32, column: u32, value: LiteralValue) {
        let kept = self.sheets[sheet].get_mut(&column).and_then(|(_, read)| read.get_mut());
        if let Some(column) = kept.and_then(Arc::get_mut) {
            column.fill(row, value);
        }
    }

    /// What stands in one cell.
    pub fn at(&self, sheet: usize, row: u32, column: u32) -> &LiteralValue {
        let kept = self.sheets[sheet].get(&column).and_then(|(_, read)| read.get());
        kept.map_or(&NOTHING, |column| column.at(row))
    }

    /// The cells of `block` on a sheet, of which `read` says what stands in a row and a column.
    pub fn cells(
        &self,
        sheet: usize,
        block: Block,
        read: impl Fn(u32, u32) -> LiteralValue,
    ) -> Cells {
        let last = block.left + (block.columns - 1);
        let load = |left: u32, rows: &[u32]| {
            let cells = rows.iter().map(|row| read(*row, left)).collect();
            Arc::new(Column::new(rows.to_vec(), cells, self.dates))
        };
        let columns = self.sheets[sheet].range(block.left..=last).map(|(left, (rows, column))| {
            (left - block.left, column.get_or_init(|| load(*left, rows)).clone())
        });
        Cells { columns: columns.collect(), block }
    }
}

/// A block, and those of its columns that hold something.
#[derive(Clone)]
pub struct Cells {
    pub block: Block,
    /// Each with how far across it stands, in order.
    columns: Vec<(u32, Arc<Column>)>,
}

impl Cells {
    pub fn new(block: Block, columns: Vec<(u32, Arc<Column>)>) -> Cells {
        Cells { block, columns }
    }

    fn column(&self, across: u32) -> Option<&Column> {
        match self.columns.get(across as usize) {
            Some((there, column)) if *there == across => Some(column),
            _ => {
                let place = self.columns.binary_search_by_key(&across, |(there, _)| *there);
                place.ok().map(|i| &*self.columns[i].1)
            }
        }
    }

    pub fn at(&self, down: u32, across: u32) -> &LiteralValue {
        self.column(across).map_or(&NOTHING, |c| c.at(self.block.top + down))
    }

    /// The text that stands there, in [`units`]. They are made once for all rules: to make them takes
    /// longer than to hold a pattern against them.
    pub fn units_at(&self, down: u32, across: u32) -> Option<&[u16]> {
        self.column(across)?.units_at(self.block.top + down)
    }

    /// Those that hold something, with how far down and across they stand: row by row, and in a row
    /// from left to right.
    pub fn filled(&self) -> Box<dyn Iterator<Item = (u32, u32, &LiteralValue)> + '_> {
        let (top, last) = (self.block.top, self.block.top + (self.block.rows - 1));
        let all = self.columns.iter().flat_map(move |(across, column)| {
            column.within(top, last).map(move |(row, value)| (row - top, *across, value))
        });
        if self.columns.len() < 2 || self.block.rows == 1 {
            return Box::new(all);
        }
        let mut all: Vec<_> = all.collect();
        all.sort_unstable_by_key(|(down, across, _)| (*down, *across));
        Box::new(all.into_iter())
    }

    /// Those of a single column that hold something, from `down` on.
    pub fn below(&self, down: u32) -> impl Iterator<Item = (u32, &LiteralValue)> {
        let (top, last) = (self.block.top, self.block.top + (self.block.rows - 1));
        let column = self.columns.iter().flat_map(move |(_, c)| c.within(top + down, last));
        column.map(move |(row, value)| (row - top, value))
    }

    /// Those of a single row that hold something, from `across` on.
    pub fn beside(&self, across: u32) -> impl Iterator<Item = (u32, &LiteralValue)> {
        let from = self.columns.partition_point(|(there, _)| *there < across);
        let row = self.columns[from..].iter().map(|(there, c)| (*there, c.at(self.block.top)));
        row.filter(|(_, value)| **value != LiteralValue::Empty)
    }

    /// How many hold something.
    pub fn count(&self) -> usize {
        let (top, last) = (self.block.top, self.block.top + (self.block.rows - 1));
        let of = |c: &Column| {
            c.rows.partition_point(|r| *r <= last) - c.rows.partition_point(|r| *r < top)
        };
        self.columns.iter().map(|(_, column)| of(column)).sum()
    }

    /// How many rows there are down to the last one that holds something.
    pub fn depth(&self) -> u32 {
        let (top, end) = (self.block.top, self.block.top + self.block.rows);
        let of = |c: &Column| c.rows[..c.rows.partition_point(|r| *r < end)].last().copied();
        let last = self.columns.iter().filter_map(|(_, column)| of(column)).max();
        last.map_or(0, |last| (last + 1).saturating_sub(top))
    }

    /// How many columns there are across to the last one that holds something.
    pub fn width(&self) -> u32 {
        let (top, end) = (self.block.top, self.block.top + self.block.rows);
        let holds = |c: &Column| {
            c.rows.partition_point(|r| *r < end) > c.rows.partition_point(|r| *r < top)
        };
        let last = self.columns.iter().rev().find(|(_, column)| holds(column));
        last.map_or(0, |(across, _)| across + 1)
    }

    /// Whether it may hold something that `SUMPRODUCT` takes for 0 and the engine for a number.
    pub fn has_odd(&self) -> bool {
        self.columns.iter().any(|(_, c)| c.has_odd())
    }

    /// How many cells hold `key`.
    pub fn count_places(&self, key: &Key) -> usize {
        self.columns.iter().map(|(_, c)| self.rows_of(c, key)[0].len()).sum()
    }

    /// Whether one of the texts here is one that only Excel can say a number for.
    pub fn has_unsure(&self, key: &Key) -> bool {
        self.columns.iter().any(|(_, c)| !self.rows_of(c, key)[1].is_empty())
    }

    /// Where `key` can stand, row by row: down and across from the corner. An unsure text is one of the
    /// places of a number.
    pub fn places(&self, key: &Key) -> Vec<(u32, u32)> {
        let mut all = Vec::with_capacity(self.count_places(key));
        for (across, column) in &self.columns {
            for rows in self.rows_of(column, key) {
                all.extend(rows.iter().map(|row| (row - self.block.top, *across)));
            }
        }
        all.sort_unstable();
        all
    }

    /// The rows of this block in which `column` holds `key`, and for a number those with an unsure
    /// text.
    fn rows_of<'a>(&self, column: &'a Column, key: &Key) -> [&'a [u32]; 2] {
        let last = self.block.top + (self.block.rows - 1);
        let within = |rows: &'a [u32]| {
            let from = rows.partition_point(|r| *r < self.block.top);
            let to = rows.partition_point(|r| *r <= last);
            &rows[from..to]
        };
        let places = column.places();
        let of = places.of.get(key).map_or(&[][..], Vec::as_slice);
        let unsure = if matches!(key, Key::Number(_)) { places.unsure.as_slice() } else { &[] };
        [within(of), within(unsure)]
    }
}

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    pub(crate) fn reference(text: &str) -> ReferenceType {
        match crate::parse_formula(text).expect("a formula").node_type {
            ASTNodeType::Reference { reference, .. } => reference,
            other => panic!("{other:?}"),
        }
    }

    /// One column from `top` on.
    pub(crate) fn column(top: u32, values: &[LiteralValue]) -> Cells {
        let held = (top..).zip(values).filter(|(_, v)| **v != LiteralValue::Empty);
        let (rows, cells) = held.map(|(row, v)| (row, v.clone())).unzip();
        let block = Block::of(&reference(&format!("A{top}:A{}", top + values.len() as u32 - 1)));
        let block = block.expect("a range");
        Cells::new(block, vec![(0, Arc::new(Column::new(rows, cells, DateSystem::Excel1900)))])
    }

    /// One row from A1 on.
    pub(crate) fn row(values: &[LiteralValue]) -> Cells {
        let one = |v: &LiteralValue| {
            Arc::new(Column::new(vec![1], vec![v.clone()], DateSystem::Excel1900))
        };
        let block =
            Block::of(&reference("$A$1")).expect("a cell").part((0, 0), (1, values.len() as u32));
        Cells::new(block, (0..).zip(values.iter().map(one)).collect())
    }

    pub(crate) fn text(t: &str) -> LiteralValue {
        LiteralValue::Text(t.to_string())
    }

    #[test]
    fn a_value_is_found_where_it_stands() {
        let number = LiteralValue::Number;
        let mut cells = column(
            3,
            &[
                number(7.0),
                text("007"),
                LiteralValue::Empty,
                text("Smith "),
                text("$7"),
                number(0.1 + 0.2),
                text("SMITH "),
            ],
        );
        assert_eq!(cells.places(&Key::number(7.0)), [(0, 0), (1, 0), (4, 0)]);
        assert_eq!(cells.count_places(&Key::number(7.0)), 2);
        assert!(cells.has_unsure(&Key::number(7.0)));
        assert_eq!(cells.places(&Key::Text("smith ".to_string())), [(3, 0), (6, 0)]);
        assert_eq!(cells.places(&Key::number(0.3)), [(4, 0), (5, 0)]);
        assert!(cells.has_odd());
        assert_eq!((cells.filled().count(), cells.count(), cells.depth()), (6, 6, 7));
        for (down, expected) in [(0, number(7.0)), (2, NOTHING.clone()), (3, text("Smith "))] {
            assert_eq!(cells.at(down, 0), &expected);
        }
        assert_eq!((cells.at(60, 0), cells.at(0, 1)), (&NOTHING, &NOTHING));
        assert_eq!(cells.units_at(6, 0), Some(&*units("smith ")));
        for (down, across) in [(0, 0), (2, 0), (60, 0), (0, 1)] {
            assert_eq!(cells.units_at(down, across), None, "{down}, {across}");
        }
        // Of a part only what lies in it.
        cells.block = cells.block.part((1, 0), (2, 1));
        assert_eq!(cells.places(&Key::number(7.0)), [(0, 0)]);
        assert_eq!((cells.filled().count(), cells.count(), cells.depth()), (1, 1, 1));
        cells.block = cells.block.part((1, 0), (1, 1));
        assert_eq!((cells.count(), cells.depth()), (0, 0));
    }

    /// A sheet with one cell in its last row and column costs one cell and not all before it.
    #[test]
    fn a_block_goes_row_by_row_and_passes_over_what_is_empty() {
        let last = (MAX_ROW as u32, MAX_COL as u32);
        let book = Book::new(vec![vec![(2, 2), last, (1, 3), (2, 1)]], DateSystem::Excel1900);
        let read = |row, column| LiteralValue::Int(i64::from(row * 10 + column));
        let whole = Block::of(&reference("$1:$1048576")).expect("all rows");
        let cells = book.cells(0, whole.clone(), read);
        let places: Vec<_> = cells.filled().map(|(down, across, _)| (down, across)).collect();
        assert_eq!(places, [(0, 2), (1, 0), (1, 1), (last.0 - 1, last.1 - 1)]);
        assert_eq!(cells.at(1, 1), &LiteralValue::Int(22));
        assert_eq!(cells.at(5, 5), &LiteralValue::Empty);
        assert_eq!((cells.depth(), cells.width()), last);
        let above = book.cells(0, whole.part((0, 0), (2, last.1)), read);
        assert_eq!((above.depth(), above.width()), (2, 3));
        assert_eq!(book.cells(0, whole.part((0, 1), (2, 1)), read).filled().count(), 1);
    }

    #[test]
    fn a_block_is_a_reference_again() {
        for text in ["$B$2", "$B$2:$B$2", "$B$2:$D$9", "$B:$D", "$2:$9", "Other!$A$1"] {
            let block = Block::of(&reference(text)).expect("cells");
            let said = formualizer_parse::pretty::canonical_formula(&block.node());
            assert_eq!(said, format!("={text}"));
        }
    }
}
