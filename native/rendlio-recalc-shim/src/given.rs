//! What a part of a formula comes to: one value, several, or cells that stay a reference.

use formualizer_common::{ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{ASTNode, ASTNodeType};

use crate::cells::Cells;
use crate::corrections::{error, literal, unanswered};

/// Computed values in rows and columns, row by row in one piece. The engine keeps a list for every
/// row, and making 5,000 of them for a column takes longer than comparing its cells.
#[derive(Clone, Debug, PartialEq)]
pub struct List {
    pub rows: usize,
    pub columns: usize,
    pub values: Vec<LiteralValue>,
}

impl List {
    pub fn of(rows: &[Vec<LiteralValue>]) -> List {
        let columns = rows.first().map_or(0, Vec::len);
        List { rows: rows.len(), columns, values: rows.concat() }
    }

    fn node(self) -> ASTNode {
        let mut rows = Vec::with_capacity(self.rows);
        let mut values = self.values.into_iter();
        for _ in 0..self.rows {
            rows.push(values.by_ref().take(self.columns).collect());
        }
        literal(LiteralValue::Array(rows))
    }
}

/// What a function is given, and what it hands back.
#[derive(Clone)]
pub enum Given {
    /// Nothing between two commas, which counts as 0.
    Omitted,
    One(LiteralValue),
    List(List),
    Cells(Cells),
}

static ZERO: LiteralValue = LiteralValue::Number(0.0);

impl Given {
    pub fn of(value: LiteralValue) -> Given {
        match value {
            LiteralValue::Array(rows) => Given::List(List::of(&rows)),
            one => Given::One(one),
        }
    }

    /// Computed values: a list of one is that one.
    pub fn list(rows: usize, columns: usize, mut values: Vec<LiteralValue>) -> Given {
        match values.len() {
            1 => Given::One(values.remove(0)),
            _ => Given::List(List { rows, columns, values }),
        }
    }

    pub fn size(&self) -> (usize, usize) {
        match self {
            Given::Omitted | Given::One(_) => (1, 1),
            Given::List(list) => (list.rows, list.columns),
            Given::Cells(cells) => (cells.block.rows as usize, cells.block.columns as usize),
        }
    }

    pub fn is_several(&self) -> bool {
        match self {
            Given::Omitted | Given::One(_) => false,
            Given::List(_) => true,
            Given::Cells(cells) => !cells.block.is_one(),
        }
    }

    /// How many values it stands for, where it is several.
    pub fn spread_size(&self) -> usize {
        let (rows, columns) = self.size();
        if self.is_several() {
            rows * columns
        } else {
            0
        }
    }

    /// How many of them are not empty.
    pub fn count(&self) -> usize {
        match self {
            Given::List(list) => list.values.len(),
            Given::Cells(cells) if !cells.block.is_one() => cells.count(),
            _ => 0,
        }
    }

    /// What goes with row `i` and column `j` of the other arguments: a single row or column goes with
    /// all of them.
    pub fn at(&self, i: usize, j: usize) -> Option<&LiteralValue> {
        let (rows, columns) = self.size();
        let (i, j) = (if rows == 1 { 0 } else { i }, if columns == 1 { 0 } else { j });
        if i >= rows || j >= columns {
            return None;
        }
        match self {
            Given::Omitted => Some(&ZERO),
            Given::One(v) => Some(v),
            Given::List(list) => list.values.get(i * columns + j),
            Given::Cells(cells) => Some(cells.at(i as u32, j as u32)),
        }
    }

    /// The one value it is. `INDEX` hands back a whole column for row 0, and that it is 0 no parse can
    /// see. Excel then asks a function of one value once for each cell, and nothing here is laid out so.
    pub fn value(&self) -> LiteralValue {
        match self {
            several if several.is_several() => {
                unanswered("a row or column number that turns out to be 0")
            }
            one => one.first(),
        }
    }

    /// The top-left value, which is a formula's own.
    pub fn first(&self) -> LiteralValue {
        self.at(0, 0).cloned().unwrap_or(LiteralValue::Empty)
    }

    /// All of them for `rows` and `columns`, row by row, and `#N/A` where there are not so many.
    pub fn spread(self, rows: usize, columns: usize) -> Vec<LiteralValue> {
        match self {
            Given::List(list) if (list.rows, list.columns) == (rows, columns) => list.values,
            fewer => {
                let at = |n: usize| fewer.at(n / columns, n % columns).cloned();
                let or_none = |v: Option<_>| v.unwrap_or_else(|| error(ExcelErrorKind::Na));
                (0..rows * columns).map(|n| or_none(at(n))).collect()
            }
        }
    }

    /// What `f` makes of each.
    pub fn map(self, f: impl Fn(&LiteralValue) -> LiteralValue) -> Given {
        let (rows, columns) = self.size();
        match self {
            Given::Omitted => Given::One(f(&ZERO)),
            Given::One(v) => Given::One(f(&v)),
            several => {
                let mut values = several.spread(rows, columns);
                values.iter_mut().for_each(|v| *v = f(v));
                Given::list(rows, columns, values)
            }
        }
    }

    /// As the engine takes it.
    pub fn node(self) -> ASTNode {
        match self {
            Given::Omitted => ASTNode::new(ASTNodeType::Omitted, None),
            Given::One(v) => literal(v),
            Given::List(list) => list.node(),
            Given::Cells(cells) => cells.block.node(),
        }
    }
}

/// How many rows and columns all of them have together.
pub fn size_of_all(given: &[Given]) -> (usize, usize) {
    let sizes = given.iter().map(Given::size);
    sizes.fold((0, 0), |all, one| (all.0.max(one.0), all.1.max(one.1)))
}
