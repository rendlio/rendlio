//! A rectangle of cells, and what a sheet holds.

use std::collections::{BTreeMap, BTreeSet, HashMap};

use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::corrections::{first_digits, number_of};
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
}

impl Block {
    pub fn of(node: &ASTNode) -> Option<Block> {
        let ASTNodeType::Reference { reference, .. } = &node.node_type else {
            return None;
        };
        match reference {
            ReferenceType::Cell { sheet, row, col, .. } => {
                Some(Block { sheet: sheet.clone(), top: *row, left: *col, rows: 1, columns: 1 })
            }
            ReferenceType::Range { sheet, start_row, start_col, end_row, end_col, .. } => {
                let (top, bottom) = (start_row.unwrap_or(1), end_row.unwrap_or(MAX_ROW as u32));
                let (left, right) = (start_col.unwrap_or(1), end_col.unwrap_or(MAX_COL as u32));
                Some(Block {
                    sheet: sheet.clone(),
                    top: top.min(bottom),
                    left: left.min(right),
                    rows: top.abs_diff(bottom) + 1,
                    columns: left.abs_diff(right) + 1,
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
        }
    }

    pub fn cell(&self, down: u32, across: u32) -> Block {
        self.part((down, across), (1, 1))
    }

    pub fn is_one(&self) -> bool {
        (self.rows, self.columns) == (1, 1)
    }

    pub fn count(&self) -> u64 {
        u64::from(self.rows) * u64::from(self.columns)
    }

    /// The reference again. One cell is a cell, and [`Block::range`] says it as a range.
    pub fn node(&self) -> ASTNode {
        if !self.is_one() {
            return self.range();
        }
        node(ReferenceType::Cell {
            sheet: self.sheet.clone(),
            row: self.top,
            col: self.left,
            row_abs: true,
            col_abs: true,
        })
    }

    pub fn range(&self) -> ASTNode {
        node(ReferenceType::Range {
            sheet: self.sheet.clone(),
            start_row: Some(self.top),
            start_col: Some(self.left),
            end_row: Some(self.top + (self.rows - 1)),
            end_col: Some(self.left + (self.columns - 1)),
            start_row_abs: true,
            start_col_abs: true,
            end_row_abs: true,
            end_col_abs: true,
        })
    }
}

fn node(reference: ReferenceType) -> ASTNode {
    ASTNode::new(ASTNodeType::Reference { original: String::new(), reference }, None)
}

/// A value that `COUNTIF` counts and the engine does not, or not in every cell that has it.
#[derive(Clone, Debug, Hash, PartialEq, Eq)]
pub enum Key {
    /// A text that shows this number, by the bits of its first 15 digits.
    Number(u64),
    /// A text the engine reads in another way ([`is_aside`]), folded.
    Text(String),
    Truth(bool),
    Error(ExcelErrorKind),
}

impl Key {
    pub fn number(n: f64) -> Key {
        Key::Number((first_digits(n) + 0.0).to_bits())
    }
}

/// Whether the engine's `COUNTIF` finds other cells than Excel's for this text.
pub fn is_aside(text: &str) -> bool {
    text.is_empty() || text.trim() != text || text.contains(['ß', '\\'])
}

/// A text as Excel compares it for equality.
pub fn fold(text: &str) -> String {
    text.to_lowercase().replace('ß', "ss")
}

/// Some cells of one column: how far down and across from the corner of a block, and how many.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Run {
    pub down: u32,
    pub across: u32,
    pub rows: u32,
}

/// What one sheet holds, as far as the questions the engine answers differently have to know.
#[derive(Default)]
pub struct Used {
    /// The last row and the last column with a value.
    pub rows: u32,
    pub columns: u32,
    /// Column by column, the rows of the values in [`Key`].
    aside: BTreeMap<u32, HashMap<Key, Vec<u32>>>,
    /// The columns with a number of more than 15 digits, `0.1+0.2`.
    long: BTreeSet<u32>,
    /// The columns with a text that holds a character of two UTF-16 units, an emoji mostly.
    wide: BTreeSet<u32>,
    /// Column by column, the texts that only Excel can say a number for.
    unsure: BTreeMap<u32, Vec<(u32, String)>>,
}

impl Used {
    /// A sheet nothing is known of, and nothing is cut from.
    pub fn unknown() -> Used {
        Used { rows: u32::MAX - 1, columns: u32::MAX - 1, ..Default::default() }
    }

    pub fn note(&mut self, row: u32, column: u32, value: &LiteralValue, dates: DateSystem) {
        self.rows = self.rows.max(row);
        self.columns = self.columns.max(column);
        let mut keep = |key| {
            let rows = self.aside.entry(column).or_default().entry(key).or_default();
            // Files hold their rows in order, and nothing obliges a caller to.
            let at = rows.partition_point(|r| *r < row);
            rows.insert(at, row);
        };
        match value {
            LiteralValue::Boolean(b) => keep(Key::Truth(*b)),
            LiteralValue::Error(e) => keep(Key::Error(e.kind)),
            LiteralValue::Text(text) => {
                match read(text, dates) {
                    Reading::Number(n) => keep(Key::number(n)),
                    Reading::Unsure => {
                        self.unsure.entry(column).or_default().push((row, text.clone()));
                    }
                    Reading::No => {}
                }
                if text.chars().any(|c| c.len_utf16() > 1) {
                    self.wide.insert(column);
                }
                if is_aside(text) {
                    let at = self.aside.entry(column).or_default();
                    let rows = at.entry(Key::Text(fold(text))).or_default();
                    rows.insert(rows.partition_point(|r| *r < row), row);
                }
            }
            other => {
                let is_long = |n: f64| n.fract() != 0.0 && first_digits(n) != n;
                if number_of(other).is_some_and(is_long) {
                    self.long.insert(column);
                }
            }
        }
    }

    /// Whether `block` may hold a number of more than 15 digits.
    pub fn has_long(&self, block: &Block) -> bool {
        self.long.range(block.left..block.left + block.columns).next().is_some()
    }

    /// Whether `block` may hold a text with a character of two units.
    pub fn has_wide(&self, block: &Block) -> bool {
        self.wide.range(block.left..block.left + block.columns).next().is_some()
    }

    /// The part of `block` that lies in the used part of the sheet, in rows and columns.
    pub fn part_of(&self, block: &Block) -> (u32, u32) {
        let along = |from: u32, size: u32, last: u32| size.min((last + 1).saturating_sub(from));
        (along(block.top, block.rows, self.rows), along(block.left, block.columns, self.columns))
    }

    /// Where `block` holds `key`, in runs of neighbouring rows.
    pub fn find(&self, block: &Block, key: &Key) -> Vec<Run> {
        let mut runs: Vec<Run> = Vec::new();
        let last = block.top + (block.rows - 1);
        for (column, held) in self.aside.range(block.left..block.left + block.columns) {
            let Some(rows) = held.get(key) else {
                continue;
            };
            let across = column - block.left;
            let from = rows.partition_point(|r| *r < block.top);
            for row in rows[from..].iter().take_while(|r| **r <= last) {
                let down = row - block.top;
                match runs.last_mut() {
                    Some(run) if run.across == across && run.down + run.rows == down => {
                        run.rows += 1;
                    }
                    _ => runs.push(Run { down, across, rows: 1 }),
                }
            }
        }
        runs
    }

    /// The texts in `block` that only Excel can say a number for.
    pub fn unsure<'a>(&'a self, block: &'a Block) -> impl Iterator<Item = &'a str> {
        let rows = block.top..=block.top + (block.rows - 1);
        self.unsure
            .range(block.left..block.left + block.columns)
            .flat_map(|(_, texts)| texts)
            .filter(move |(row, _)| rows.contains(row))
            .map(|(_, text)| text.as_str())
    }

    /// Whether `block` may hold an error.
    pub fn has_error(&self, block: &Block) -> bool {
        let mut held = self.aside.range(block.left..block.left + block.columns);
        held.any(|(_, keys)| keys.keys().any(|key| matches!(key, Key::Error(_))))
    }

    /// Whether `block` holds a truth value.
    pub fn has_truth(&self, block: &Block) -> bool {
        [true, false].iter().any(|b| !self.find(block, &Key::Truth(*b)).is_empty())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn what_a_sheet_holds_is_found_again_in_runs() {
        let mut used = Used::default();
        let text = |t: &str| LiteralValue::Text(t.to_string());
        for (row, value) in [
            (2, text("7")),
            (3, text("007")),
            (5, text("7.0")),
            (6, text("Smith ")),
            (7, text("$7")),
        ] {
            used.note(row, 1, &value, DateSystem::Excel1900);
        }
        used.note(9, 3, &LiteralValue::Boolean(true), DateSystem::Excel1900);
        let tree = crate::parse_formula("$A$1:$C$9").expect("parse");
        let block = Block::of(&tree).expect("a block");
        assert_eq!(
            used.find(&block, &Key::number(7.0)),
            [Run { down: 1, across: 0, rows: 2 }, Run { down: 4, across: 0, rows: 1 }]
        );
        assert_eq!(used.find(&block.part((2, 0), (3, 1)), &Key::number(7.0)).len(), 2);
        assert_eq!(used.find(&block, &Key::Text("smith ".to_string())).len(), 1);
        assert_eq!(used.unsure(&block).collect::<Vec<_>>(), ["$7"]);
        assert!(used.has_truth(&block) && !used.has_truth(&block.part((0, 0), (9, 2))));
        assert_eq!((used.rows, used.columns), (9, 3));
        assert_eq!(used.part_of(&block.part((4, 2), (100, 5))), (5, 1));
    }
}
