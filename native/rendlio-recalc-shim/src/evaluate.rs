//! The order in which the engine is asked: one call at a time, the innermost first.
//!
//! The engine computes them (ADR-002), all but a few whose answer nothing around it puts right: sums and
//! ranks are read off its cells here, counts in [`crate::criteria`] and the place of a lookup in
//! [`crate::lookup`]. It is not handed the whole tree, because it plans the whole subtree again at
//! every node: a formula of 63 nested `IF`s, which FS-11 §3.2
//! allows, took longer than a minute over 2,000 cells. With its arguments already values, a call
//! costs what the call costs, and nothing here recurses deeper than the formula is nested.
//!
//! Asking in order is also where a **reference stays a reference**. `IF`, `CHOOSE` and `INDEX` hand
//! back the cell they pick and not what is in it, and it matters: `SUM(IF(TRUE,$B$1))` passes over
//! a text in B1 that `SUM("7")` would count, `ISBLANK(INDEX($A$1:$A$9,3))` can be true, and an
//! `INDEX` below the last used row finds an empty cell. So a call comes back as a value or as a
//! reference ([`Sheet::reduce`]), and a lookup looks at the cell it found.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`).

use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_eval::interpreter::Interpreter;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};
use formualizer_workbook::Workbook;

use crate::cells::{Block, Book, Cells};
use crate::corrections::{
    call, error, expand, filled, is_excels, literal, near, number_of, take_unanswered, to_logical,
    to_number, unanswered, vanishes, LATER, PREFIX,
};
use crate::criteria;
use crate::lookup::{Line, Way};
use crate::reanchor::{children, map_children};
use crate::shape::{shape, takes_all, Shape};

/// One sheet of a loaded workbook, to evaluate expressions on.
pub struct Sheet<'a> {
    pub wb: &'a Workbook,
    /// The names of all sheets, and which one it is.
    pub sheets: &'a [String],
    pub number: usize,
    pub book: &'a Book,
    pub dates: DateSystem,
}

/// Why there is no value.
pub enum Failure {
    /// The engine failed in a way that is none of Excel's errors.
    Engine(String),
    /// Excel reads the values that came up in a way nothing here reproduces.
    Unanswered(&'static str),
}

/// The evaluated cell.
type At = (u32, u32);

impl Sheet<'_> {
    /// The value of `tree` at one cell.
    pub fn value(&self, tree: &ASTNode, row: u32, col: u32) -> Result<LiteralValue, Failure> {
        self.answered(|| self.reduce(tree, (row, col)).and_then(|n| self.read(&n, (row, col))))
    }

    /// `tree` with every part that is the same for all cells of a rule computed once.
    pub fn settled(&self, tree: &ASTNode) -> ASTNode {
        if is_leaf(tree) {
            return tree.clone();
        }
        if !moves(tree) {
            // A part without an answer stays as it is: the rule may never ask for it.
            if let Ok(node) = self.answered(|| self.reduce(tree, (1, 1))) {
                return node;
            }
        }
        map_children(tree, &mut |child| self.settled(child))
    }

    fn answered<T>(&self, ask: impl FnOnce() -> Result<T, ExcelError>) -> Result<T, Failure> {
        take_unanswered();
        let answer = ask();
        if let Some(why) = take_unanswered() {
            return Err(Failure::Unanswered(why));
        }
        answer.map_err(|e| Failure::Engine(e.to_string()))
    }

    /// One question, its arguments being values and references.
    fn ask(&self, question: &ASTNode, (row, col): At) -> Result<LiteralValue, ExcelError> {
        let wb = self.wb.engine();
        let at = formualizer_eval::Coord::from_excel(row, col, true, true);
        let name = &self.sheets[self.number];
        let id = wb.sheet_id(name).unwrap_or_default();
        // The evaluated cell is the origin, so `ROW()` and `COLUMN()` answer for it, and nothing is
        // written into the model.
        let cell = formualizer_eval::CellRef::new(id, at);
        match Interpreter::new_with_cell(wb, name, cell).evaluate_ast(question) {
            Ok(value) => Ok(value.into_literal()),
            // Some of the engine's functions report an error as a value and some as a failed call;
            // Excel knows only the first.
            Err(e) if is_excels(e.kind) => Ok(LiteralValue::Error(e)),
            Err(e) => Err(e),
        }
    }

    /// What a reduced node holds.
    fn read(&self, node: &ASTNode, at: At) -> Result<LiteralValue, ExcelError> {
        match &node.node_type {
            ASTNodeType::Literal(value) => Ok(value.clone()),
            _ => self.ask(node, at),
        }
    }

    /// The cells of a reference. `None` where no sheet has its name.
    fn cells(&self, block: &Block) -> Option<Cells> {
        let sheet = match &block.sheet {
            Some(name) => self.sheets.iter().position(|s| s == name)?,
            None => self.number,
        };
        let read = |row, column| {
            let value = self.wb.get_value(&self.sheets[sheet], row, column);
            value.unwrap_or(LiteralValue::Empty)
        };
        Some(self.book.cells(sheet, block, read))
    }

    /// `node` as one value, or as the reference it hands back.
    fn reduce(&self, node: &ASTNode, at: At) -> Result<ASTNode, ExcelError> {
        match &node.node_type {
            ASTNodeType::Literal(_) | ASTNodeType::Omitted | ASTNodeType::Reference { .. } => {
                Ok(node.clone())
            }
            ASTNodeType::Array(rows) => {
                let cell = |n: &ASTNode| {
                    self.reduce(n, at).and_then(|n| self.read(&n, at)).map(|v| filled(&v))
                };
                let rows = rows.iter().map(|r| r.iter().map(cell).collect::<Result<_, _>>());
                Ok(literal(LiteralValue::Array(rows.collect::<Result<_, _>>()?)))
            }
            ASTNodeType::Function { name, args } => self.function(name, args, at),
            _ => self.whole(node, at),
        }
    }

    /// The engine's answer to `node` once its parts are reduced.
    fn whole(&self, node: &ASTNode, at: At) -> Result<ASTNode, ExcelError> {
        let mut failed = None;
        let question = map_children(node, &mut |child| {
            self.reduce(child, at).unwrap_or_else(|e| {
                failed.get_or_insert(e);
                child.clone()
            })
        });
        match failed {
            Some(e) => Err(e),
            None => self.ask(&question, at).map(literal),
        }
    }

    fn function(&self, name: &str, args: &[ASTNode], at: At) -> Result<ASTNode, ExcelError> {
        match (name, args) {
            ("IF", [condition, branches @ ..]) => {
                let condition = self.reduce(condition, at)?;
                if is_several(&condition) && shape(&args[0]) == Shape::One {
                    return Ok(literal(unanswered(
                        "a row or column number that turns out to be 0",
                    )));
                }
                let truth = match self.read(&condition, at)? {
                    LiteralValue::Boolean(b) => Some(b),
                    LiteralValue::Empty => Some(false),
                    other => number_of(&other).map(|n| n != 0.0),
                };
                // The branch that is not taken is not asked.
                match truth.and_then(|b| branches.get(usize::from(!b))) {
                    Some(taken) if !matches!(taken.node_type, ASTNodeType::Omitted) => {
                        return self.reduce(taken, at)
                    }
                    _ => {}
                }
                let skipped = truth.map(|b| usize::from(b) + 1);
                let mut asked = vec![condition];
                for (i, branch) in args.iter().enumerate().skip(1) {
                    asked.push(match skipped {
                        Some(s) if s == i => literal(LiteralValue::Empty),
                        _ => self.reduce(branch, at)?,
                    });
                }
                return self.ask(&call(name, asked), at).map(literal);
            }
            ("CHOOSE", [pick, choices @ ..]) => {
                let pick = self.read(&self.reduce(pick, at)?, at)?;
                if !matches!(pick, LiteralValue::Array(_)) {
                    return Ok(match self.whole_number(&pick, false) {
                        Ok(n) if n >= 1.0 && n <= choices.len() as f64 => {
                            return self.reduce(&choices[n as usize - 1], at)
                        }
                        Ok(_) => literal(error(ExcelErrorKind::Value)),
                        Err(e) => literal(e),
                    });
                }
            }
            _ => {}
        }

        let plain = name.strip_prefix(LATER).unwrap_or(name);
        let mut asked = Vec::with_capacity(args.len());
        for (i, arg) in args.iter().enumerate() {
            let reduced = self.reduce(arg, at)?;
            // `INDEX` hands back a whole column for row 0, and that it is 0 no parse can see. Excel
            // then asks a function of one value once for each cell, and nothing here is laid out so.
            if is_several(&reduced)
                && !plain.starts_with(PREFIX)
                && !takes_all(plain, i)
                && shape(arg) == Shape::One
            {
                return Ok(literal(unanswered("a row or column number that turns out to be 0")));
            }
            asked.push(reduced);
        }
        if let Some(name) = name.strip_prefix(LATER) {
            return self.reduce(&expand(name, asked), at);
        }
        if matches!(name, "SUM" | "AVERAGE" | "MIN" | "MAX" | "MEDIAN") && has_two_errors(&asked) {
            return Ok(literal(unanswered("one of two errors")));
        }
        if let Some(answer) = self.with_values(name, &asked, at)? {
            return Ok(answer);
        }
        if matches!(name, "RENDLIO.AND" | "RENDLIO.OR") {
            // Both pass over a text in a cell, so a single one has to look like cells.
            for arg in &mut asked {
                if let Some(block) = Block::of(arg) {
                    *arg = self.held(&block);
                }
            }
        }
        self.ask(&call(name, asked), at).map(literal)
    }

    /// The calls that are not simply asked. `None` where the engine's own answer is Excel's.
    fn with_values(
        &self,
        name: &str,
        args: &[ASTNode],
        at: At,
    ) -> Result<Option<ASTNode>, ExcelError> {
        let block = |i: usize| args.get(i).and_then(Block::of);
        Ok(match name {
            // What `SUM` reads of computed values; of a reference it reads the cells itself.
            "RENDLIO.NUMBERS" | "RENDLIO.COUNTED" | "RENDLIO.GIVEN" => {
                args.first().filter(|a| Block::of(a).is_some()).cloned()
            }
            "INDEX" => match block(0) {
                Some(range) => Some(self.index(&range, &args[1..], at)?),
                None => None,
            },
            "MATCH" => match self.line(args.get(1)) {
                Some(line) => {
                    let way = match args.get(2).map_or(Ok(1.0), |way| self.sign(way, at)?) {
                        Ok(n) if n > 0.0 => Way::Rising,
                        Ok(n) if n < 0.0 => Way::Falling,
                        Ok(_) => Way::None,
                        Err(e) => return Ok(Some(literal(e))),
                    };
                    let place = line.find(&self.read(&args[0], at)?, way);
                    Some(literal(
                        place.map_or_else(|e| e, |i| LiteralValue::Number(f64::from(i) + 1.0)),
                    ))
                }
                None => None,
            },
            "VLOOKUP" | "HLOOKUP" => match block(1) {
                Some(table) => self.lookup(name == "VLOOKUP", args, &table, at)?,
                None => None,
            },
            "COUNTIF" | "COUNTIFS" | "SUMIF" | "SUMIFS" => self.count(name, args, at)?,
            "SUM" | "AVERAGE" => self.sum(name == "AVERAGE", args)?.map(literal),
            "SUMPRODUCT" => {
                let mut zeroed = Vec::with_capacity(args.len());
                for arg in args {
                    let block = Block::of(arg);
                    zeroed.push(match &block {
                        // One cell is not several, and with nothing in it no number either.
                        Some(b) if b.is_one() && self.read(arg, at)? == LiteralValue::Empty => {
                            return Ok(Some(literal(error(ExcelErrorKind::Value))))
                        }
                        // Without a truth value or a text with a digit in it the engine is right.
                        Some(b) if !self.cells(b).is_some_and(|cells| cells.has_odd()) => {
                            arg.clone()
                        }
                        _ => literal(self.ask(&call("RENDLIO.ZEROED", vec![arg.clone()]), at)?),
                    });
                }
                Some(literal(self.ask(&call(name, zeroed), at)?))
            }
            "RANK" => match block(1) {
                Some(range) => self.rank(args, &range, at)?.map(literal),
                None => None,
            },
            _ => None,
        })
    }

    /// `RANK`: one more than there are greater ones, or smaller ones. Numbers are equal to the last bit.
    fn rank(
        &self,
        args: &[ASTNode],
        among: &Block,
        at: At,
    ) -> Result<Option<LiteralValue>, ExcelError> {
        let Some(cells) = self.cells(among) else {
            return Ok(None);
        };
        let what = match self.read(&args[0], at)? {
            LiteralValue::Boolean(b) => f64::from(u8::from(b)),
            LiteralValue::Empty => 0.0,
            other => match number_of(&other) {
                Some(n) => n,
                None => return Ok(Some(other)),
            },
        };
        let is_rising = match args.get(2).map_or(Ok(0.0), |way| self.sign(way, at)?) {
            Ok(n) => n != 0.0,
            Err(e) => return Ok(Some(e)),
        };
        let (mut before, mut is_there) = (0, false);
        for (_, _, v) in cells.filled() {
            match number_of(v) {
                Some(n) if n == what => is_there = true,
                Some(n) => before += u32::from((n < what) == is_rising),
                None if matches!(v, LiteralValue::Error(_)) => return Ok(Some(v.clone())),
                None => {}
            }
        }
        Ok(Some(if is_there {
            LiteralValue::Number(f64::from(before) + 1.0)
        } else {
            error(ExcelErrorKind::Na)
        }))
    }

    /// A reference for one of the functions in [`crate::corrections`], which read every cell of it:
    /// no further than the sheet is used.
    fn held(&self, block: &Block) -> ASTNode {
        let is_line = block.count() > u64::from(u16::MAX);
        match self.cells(block).filter(|_| is_line) {
            Some(cells) => block.part((0, 0), cells.extent()).range(),
            None => block.range(),
        }
    }

    /// A row, a column or a list to look in. `None` where it is none, or stands on no sheet.
    fn line(&self, node: Option<&ASTNode>) -> Option<Line> {
        let node = node?;
        if let ASTNodeType::Literal(LiteralValue::Array(rows)) = &node.node_type {
            let is_line = rows.len() == 1 || rows.iter().all(|row| row.len() == 1);
            return is_line.then(|| Line::Values(rows.iter().flatten().cloned().collect()));
        }
        let cells = self.cells(&Block::of(node)?)?;
        match (cells.block.rows, cells.block.columns) {
            (_, 1) => Some(Line::Column(cells)),
            (1, _) => Some(Line::Row(cells)),
            _ => None,
        }
    }

    /// The last argument of a lookup or of `RANK`, of which only the sign matters.
    fn sign(&self, arg: &ASTNode, at: At) -> Result<Result<f64, LiteralValue>, ExcelError> {
        Ok(match to_number(&to_logical(&self.read(arg, at)?), self.dates, false) {
            LiteralValue::Boolean(b) => Ok(f64::from(u8::from(b))),
            other => number_of(&other).ok_or(other),
        })
    }

    /// A row or a column number, [`near`] a whole one, or a place in `CHOOSE`, which is cut.
    fn whole_number(&self, v: &LiteralValue, is_near: bool) -> Result<f64, LiteralValue> {
        let v = if is_near { near(v, self.dates) } else { to_number(v, self.dates, false) };
        match v {
            LiteralValue::Boolean(b) => Ok(f64::from(u8::from(b))),
            other => number_of(&other).map(f64::floor).ok_or(other),
        }
    }

    /// The cell or the cells `INDEX` picks.
    fn index(&self, of: &Block, lines: &[ASTNode], at: At) -> Result<ASTNode, ExcelError> {
        let mut picked = Vec::new();
        for line in lines {
            let n = match line.node_type {
                ASTNodeType::Omitted => Ok(0.0),
                _ => self.whole_number(&self.read(line, at)?, true),
            };
            match n {
                Ok(n) => picked.push(n),
                Err(e) => return Ok(literal(e)),
            }
        }
        let (row, column) = match picked[..] {
            [n] if of.rows == 1 => (1.0, n),
            [n] if of.columns == 1 => (n, 1.0),
            [_] => return Ok(literal(error(ExcelErrorKind::Ref))),
            [row, column] => (row, column),
            _ => return Ok(literal(error(ExcelErrorKind::Value))),
        };
        if row < 0.0 || column < 0.0 {
            return Ok(literal(error(ExcelErrorKind::Value)));
        }
        if row > f64::from(of.rows) || column > f64::from(of.columns) {
            return Ok(literal(error(ExcelErrorKind::Ref)));
        }
        // Row 0 is every row, column 0 every column.
        let along = |n: f64, all: u32| if n == 0.0 { (0, all) } else { (n as u32 - 1, 1) };
        let ((down, rows), (across, columns)) = (along(row, of.rows), along(column, of.columns));
        Ok(of.part((down, across), (rows, columns)).node())
    }

    /// `VLOOKUP` and `HLOOKUP`. `None` leaves the answer, an error most likely, to the engine.
    fn lookup(
        &self,
        is_vertical: bool,
        args: &[ASTNode],
        table: &Block,
        at: At,
    ) -> Result<Option<ASTNode>, ExcelError> {
        let line = match args.get(2) {
            Some(line) => self.whole_number(&self.read(line, at)?, true),
            None => return Ok(None),
        };
        let lines = if is_vertical { table.columns } else { table.rows };
        let line = match line {
            Ok(n) if n >= 1.0 && n <= f64::from(lines) => n as u32 - 1,
            _ => return Ok(None),
        };
        let keys =
            table.part((0, 0), if is_vertical { (table.rows, 1) } else { (1, table.columns) });
        let Some(keys) = self.cells(&keys) else {
            return Ok(None);
        };
        let keys = if is_vertical { Line::Column(keys) } else { Line::Row(keys) };
        let way = match args.get(3).map_or(Ok(1.0), |way| self.sign(way, at)?) {
            Ok(n) if n != 0.0 => Way::Rising,
            Ok(_) => Way::None,
            Err(e) => return Ok(Some(literal(e))),
        };
        Ok(Some(literal(match keys.find(&self.read(&args[0], at)?, way) {
            // An empty cell that is found is empty, and the engine says 0 for it.
            Ok(i) => {
                let place = if is_vertical { (i, line) } else { (line, i) };
                self.read(&table.part(place, (1, 1)).node(), at)?
            }
            Err(e) => e,
        })))
    }

    fn count(&self, name: &str, args: &[ASTNode], at: At) -> Result<Option<ASTNode>, ExcelError> {
        // Every second argument is a criterion, and a criterion is a value.
        let is_criterion = |i: usize| match name {
            "SUMIF" => i == 1,
            "SUMIFS" => i > 0 && i.is_multiple_of(2),
            _ => i % 2 == 1,
        };
        let mut asked = Vec::with_capacity(args.len());
        let mut several = None;
        for (i, arg) in args.iter().enumerate() {
            asked.push(if is_criterion(i) {
                let value = self.read(arg, at)?;
                if let LiteralValue::Array(rows) = &value {
                    several = Some((i, rows.clone()));
                }
                literal(value)
            } else {
                arg.clone()
            });
        }
        let one = |asked: &[ASTNode]| criteria::answer(name, asked, self.dates, |b| self.cells(b));
        let Some((i, rows)) = several else {
            return Ok(one(&asked).map(literal));
        };
        // Several criteria in one argument are asked one after the other.
        let mut answers = Vec::with_capacity(rows.len());
        for row in rows {
            let mut line = Vec::with_capacity(row.len());
            for criterion in row {
                asked[i] = literal(criterion);
                match one(&asked) {
                    Some(answer) => line.push(answer),
                    None => return Ok(None),
                }
            }
            answers.push(line);
        }
        Ok(Some(literal(LiteralValue::Array(answers))))
    }

    /// `SUM` and `AVERAGE`: the numbers one after the other, a range row by row. The engine adds a
    /// column in another order, and what is left of amounts that balance is another number then.
    /// Where the last number takes nearly all of the sum before it away, Excel says 0. `None` where an
    /// argument stands on no sheet.
    fn sum(&self, is_mean: bool, args: &[ASTNode]) -> Result<Option<LiteralValue>, ExcelError> {
        let (mut before, mut total, mut count) = (0.0, 0.0, 0_u32);
        let mut add = |n: f64| {
            (before, total) = (total, total + n);
            count += 1;
        };
        // Among cells and in a list only numbers count, and an error is the answer.
        let mut add_all = |values: &mut dyn Iterator<Item = &LiteralValue>| {
            for v in values {
                match number_of(v) {
                    Some(n) => add(n),
                    None if matches!(v, LiteralValue::Error(_)) => return Err(v.clone()),
                    None => {}
                }
            }
            Ok(())
        };
        for arg in args {
            let added = match (Block::of(arg), &arg.node_type) {
                (Some(block), _) => match self.cells(&block) {
                    Some(cells) => add_all(&mut cells.filled().map(|(_, _, v)| v)),
                    None => return Ok(None),
                },
                (_, ASTNodeType::Literal(LiteralValue::Array(rows))) => {
                    add_all(&mut rows.iter().flatten())
                }
                (_, ASTNodeType::Literal(LiteralValue::Boolean(b))) => {
                    add_all(&mut [LiteralValue::Number(f64::from(u8::from(*b)))].iter())
                }
                (_, ASTNodeType::Literal(LiteralValue::Empty) | ASTNodeType::Omitted) => {
                    add_all(&mut [LiteralValue::Number(0.0)].iter())
                }
                (_, ASTNodeType::Literal(v)) if !matches!(v, LiteralValue::Text(_)) => {
                    add_all(&mut [v.clone()].iter())
                }
                _ => return Ok(None),
            };
            if let Err(e) = added {
                return Ok(Some(e));
            }
        }
        let total = if vanishes(before, total) { 0.0 } else { total };
        Ok(Some(match (is_mean, count) {
            _ if !total.is_finite() => error(ExcelErrorKind::Num),
            (true, 0) => error(ExcelErrorKind::Div),
            (true, count) => LiteralValue::Number(total / f64::from(count)),
            (false, _) => LiteralValue::Number(total),
        }))
    }
}

/// Whether a `#VALUE!` stands before another error. It is the answer where it was one before, and not
/// where a text among the arguments has just become one.
fn has_two_errors(args: &[ASTNode]) -> bool {
    let mut kinds = args.iter().filter_map(|arg| match &arg.node_type {
        ASTNodeType::Literal(LiteralValue::Error(e)) => Some(e.kind),
        _ => None,
    });
    kinds.next() == Some(ExcelErrorKind::Value) && kinds.any(|kind| kind != ExcelErrorKind::Value)
}

/// Whether a reduced node is more than one value.
fn is_several(node: &ASTNode) -> bool {
    matches!(node.node_type, ASTNodeType::Literal(LiteralValue::Array(_)))
        || Block::of(node).is_some_and(|b| !b.is_one())
}

fn is_leaf(node: &ASTNode) -> bool {
    matches!(
        node.node_type,
        ASTNodeType::Literal(_) | ASTNodeType::Omitted | ASTNodeType::Reference { .. }
    )
}

/// Whether the value of `node` can differ from one cell of a rule to the next.
fn moves(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::Reference { reference, .. } => match reference {
            ReferenceType::Cell { row_abs, col_abs, .. } => !row_abs || !col_abs,
            ReferenceType::Range {
                start_row,
                start_col,
                end_row,
                end_col,
                start_row_abs,
                start_col_abs,
                end_row_abs,
                end_col_abs,
                ..
            } => [
                (start_row, start_row_abs),
                (start_col, start_col_abs),
                (end_row, end_row_abs),
                (end_col, end_col_abs),
            ]
            .iter()
            .any(|(at, is_absolute)| at.is_some() && !**is_absolute),
            _ => true,
        },
        ASTNodeType::Function { name, args } if args.is_empty() => {
            matches!(name.to_ascii_uppercase().as_str(), "ROW" | "COLUMN")
        }
        _ => children(node).into_iter().any(moves),
    }
}
