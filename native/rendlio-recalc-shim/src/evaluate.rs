//! The order in which the engine is asked: one call at a time, the innermost first.
//!
//! The engine computes every one of them (ADR-002). It is not handed the whole tree, because it
//! plans the whole subtree again at every node: a formula of 63 nested `IF`s, which FS-11 §3.2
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

use std::cell::Cell;

use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_eval::interpreter::Interpreter;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};
use formualizer_workbook::Workbook;

use crate::cells::{Block, Used};
use crate::corrections::{
    call, expand, filled, first_digits, is_excels, literal, number_of, take_unanswered, to_number,
    unanswered, vanishes, LATER, PREFIX,
};
use crate::criteria::{Counter, Uncounted};
use crate::reanchor::{children, map_children};
use crate::shape::{shape, takes_all, Shape};

/// How many numbers that differ in their last digits `MATCH` steps over to find the equal one.
const MAX_NEAR: u32 = 50;

/// One sheet of a loaded workbook, to evaluate expressions on.
pub struct Sheet<'a> {
    pub wb: &'a Workbook,
    pub name: &'a str,
    /// What a sheet holds, `None` being this one.
    pub used: &'a dyn Fn(Option<&str>) -> &'a Used,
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
        let id = wb.sheet_id(self.name).unwrap_or_default();
        // The evaluated cell is the origin, so `ROW()` and `COLUMN()` answer for it, and nothing is
        // written into the model.
        let cell = formualizer_eval::CellRef::new(id, at);
        match Interpreter::new_with_cell(wb, self.name, cell).evaluate_ast(question) {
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
                        Ok(_) => error(ExcelErrorKind::Value),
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
        if let Some(answer) = self.with_values(name, &asked, at)? {
            return Ok(answer);
        }
        if matches!(name, "RENDLIO.AND" | "RENDLIO.OR") {
            // Both pass over a text in a cell, so a single one has to look like cells.
            asked =
                asked.iter().map(|a| Block::of(a).map_or(a.clone(), |b| self.held(&b))).collect();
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
            "MATCH" => match block(1) {
                Some(range) if self.is_zero(args.get(2), at)? => {
                    let place = self.find(&self.read(&args[0], at)?, &range, at)?;
                    Some(place.map_or_else(literal, |n| literal(LiteralValue::Number(n))))
                }
                Some(range) => Some(literal(self.near_match(args, &range, at)?)),
                None => None,
            },
            "VLOOKUP" | "HLOOKUP" => match block(1) {
                Some(table) => self.lookup(name == "VLOOKUP", args, &table, at)?,
                None => None,
            },
            "COUNTIF" | "COUNTIFS" | "SUMIF" | "SUMIFS" => self.count(name, args, at)?,
            "SUM" | "AVERAGE" => Some(literal(self.sum(name, args, at)?)),
            "SUMPRODUCT" => {
                let mut zeroed = Vec::with_capacity(args.len());
                for arg in args {
                    zeroed.push(match Block::of(arg) {
                        // One cell is not several, and with nothing in it no number either.
                        Some(b) if b.is_one() => match self.read(arg, at)? {
                            LiteralValue::Empty => return Ok(Some(error(ExcelErrorKind::Value))),
                            _ => literal(self.ask(&call("RENDLIO.ZEROED", vec![arg.clone()]), at)?),
                        },
                        // Only a truth value counts here for Excel otherwise than for the engine.
                        Some(b) if !self.used_on(&b).has_truth(&b) => arg.clone(),
                        Some(b) => literal(self.ask(&call("RENDLIO.ZEROED", vec![b.range()]), at)?),
                        None => literal(self.ask(&call("RENDLIO.ZEROED", vec![arg.clone()]), at)?),
                    });
                }
                Some(literal(self.ask(&call(name, zeroed), at)?))
            }
            "RANK" => match block(1) {
                Some(range) => Some(literal(self.rank(args, &range, at)?)),
                None => None,
            },
            _ => None,
        })
    }

    /// `RANK`. The engine takes numbers for equal that differ in the last digits, and Excel does not.
    fn rank(&self, args: &[ASTNode], among: &Block, at: At) -> Result<LiteralValue, ExcelError> {
        let answer = self.ask(&call("RANK", args.to_vec()), at)?;
        let what = number_of(&self.read(&args[0], at)?);
        let is_na = matches!(&answer, LiteralValue::Error(e) if e.kind == ExcelErrorKind::Na);
        let Some(what) = what.filter(|_| is_na || number_of(&answer).is_some()) else {
            return Ok(answer);
        };
        if !self.used_on(among).has_long(among) && first_digits(what) == what {
            return Ok(answer);
        }
        let count = |sign: &str| -> Result<f64, ExcelError> {
            let criterion = literal(LiteralValue::Text(format!("{sign}{what}")));
            let answer = self.ask(&call("COUNTIF", vec![among.range(), criterion]), at)?;
            Ok(number_of(&answer).unwrap_or(0.0))
        };
        let (more, less) = (count(">")?, count("<")?);
        let all = number_of(&self.ask(&call("COUNT", vec![among.range()]), at)?).unwrap_or(0.0);
        Ok(if more + less == all {
            LiteralValue::Error(ExcelError::new(ExcelErrorKind::Na))
        } else if args.len() < 3 || self.is_zero(args.get(2), at)? {
            LiteralValue::Number(more + 1.0)
        } else {
            LiteralValue::Number(less + 1.0)
        })
    }

    fn used_on(&self, block: &Block) -> &Used {
        (self.used)(block.sheet.as_deref())
    }

    /// A reference for one of the functions in [`crate::corrections`], which read every cell of it:
    /// no further than the sheet is used.
    fn held(&self, block: &Block) -> ASTNode {
        let (rows, columns) = self.used_on(block).part_of(block);
        let is_line = block.count() > u64::from(u16::MAX);
        if is_line && rows > 0 && columns > 0 {
            block.part((0, 0), (rows, columns)).range()
        } else if is_line {
            block.cell(0, 0).range()
        } else {
            block.range()
        }
    }

    /// A row, a column or a place as Excel cuts it: over 15 digits, or as it stands.
    fn whole_number(&self, v: &LiteralValue, by_digits: bool) -> Result<f64, LiteralValue> {
        match to_number(v, self.dates, by_digits) {
            LiteralValue::Boolean(b) => Ok(f64::from(u8::from(b))),
            LiteralValue::Empty => Ok(0.0),
            LiteralValue::Error(e) => Err(LiteralValue::Error(e)),
            other => match number_of(&other) {
                // `INDEX` takes 2.99999999999999 for 3 too, and where that ends is not known.
                Some(n) if by_digits && n != n.ceil() && n.ceil() - n < 1e-9 => {
                    Err(unanswered("a row or column number just below a whole one"))
                }
                Some(n) => Ok(n.floor()),
                None => Err(LiteralValue::Error(ExcelError::new(ExcelErrorKind::Value))),
            },
        }
    }

    fn is_zero(&self, arg: Option<&ASTNode>, at: At) -> Result<bool, ExcelError> {
        let Some(arg) = arg else {
            return Ok(false);
        };
        if matches!(arg.node_type, ASTNodeType::Omitted) {
            return Ok(true);
        }
        Ok(match self.read(arg, at)? {
            LiteralValue::Boolean(b) => !b,
            LiteralValue::Empty => true,
            other => number_of(&other).is_some_and(|n| n.trunc() == 0.0),
        })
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
            [_] => return Ok(error(ExcelErrorKind::Ref)),
            [row, column] => (row, column),
            _ => return Ok(error(ExcelErrorKind::Value)),
        };
        if row < 0.0 || column < 0.0 {
            return Ok(error(ExcelErrorKind::Value));
        }
        if row > f64::from(of.rows) || column > f64::from(of.columns) {
            return Ok(error(ExcelErrorKind::Ref));
        }
        // Row 0 is every row, column 0 every column.
        let along = |n: f64, all: u32| if n == 0.0 { (0, all) } else { (n as u32 - 1, 1) };
        let ((down, rows), (across, columns)) = (along(row, of.rows), along(column, of.columns));
        Ok(of.part((down, across), (rows, columns)).node())
    }

    /// Where `what` stands in a row or a column, counted from 1, or the error that is the answer.
    /// The engine takes numbers for equal that differ in the last digit, and Excel's `MATCH` does
    /// not.
    fn find(
        &self,
        what: &LiteralValue,
        range: &Block,
        at: At,
    ) -> Result<Result<f64, LiteralValue>, ExcelError> {
        let wanted = number_of(what);
        let mut passed = 0;
        for _ in 0..MAX_NEAR {
            let left = if range.rows == 1 {
                range.part((0, passed), (1, range.columns - passed))
            } else {
                range.part((passed, 0), (range.rows - passed, range.columns))
            };
            let zero = literal(LiteralValue::Number(0.0));
            let question = call("MATCH", vec![literal(what.clone()), left.range(), zero]);
            let place = self.ask(&question, at)?;
            let Some(place) = number_of(&place) else {
                return Ok(Err(place));
            };
            passed += place as u32;
            let there = self.read(&self.place(range, passed).node(), at)?;
            let is_equal = match (wanted, number_of(&there)) {
                (Some(a), Some(b)) => a == b,
                _ => true,
            };
            if is_equal {
                return Ok(Ok(f64::from(passed)));
            }
            if u64::from(passed) == range.count() {
                return Ok(Err(LiteralValue::Error(ExcelError::new(ExcelErrorKind::Na))));
            }
        }
        Ok(Err(unanswered("a number among very many that differ in their last digits only")))
    }

    /// The `n`th cell of a row or a column, counted from 1.
    fn place(&self, range: &Block, n: u32) -> Block {
        if range.rows == 1 {
            range.cell(0, n - 1)
        } else {
            range.cell(n - 1, 0)
        }
    }

    /// `MATCH` in ordered values: the engine's place, unless the number there and the one looked for
    /// are on two sides of the last digits.
    fn near_match(
        &self,
        args: &[ASTNode],
        range: &Block,
        at: At,
    ) -> Result<LiteralValue, ExcelError> {
        let place = self.ask(&call("MATCH", args.to_vec()), at)?;
        if let (Some(n), Some(wanted)) = (number_of(&place), number_of(&self.read(&args[0], at)?)) {
            let there = number_of(&self.read(&self.place(range, n as u32).node(), at)?);
            if there.is_some_and(|t| t != wanted && first_digits(t) == first_digits(wanted)) {
                return Ok(unanswered(
                    "two numbers in order that differ in their last digits only",
                ));
            }
        }
        Ok(place)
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
        let (keys, found) = if is_vertical {
            (table.part((0, 0), (table.rows, 1)), table.part((0, line), (table.rows, 1)))
        } else {
            (table.part((0, 0), (1, table.columns)), table.part((line, 0), (1, table.columns)))
        };
        let what = self.read(&args[0], at)?;
        if self.is_zero(args.get(3), at)? {
            return Ok(Some(match self.find(&what, &keys, at)? {
                Ok(n) => literal(self.read(&self.place(&found, n as u32).node(), at)?),
                Err(e) => literal(e),
            }));
        }
        // An empty cell that a lookup finds is empty, and the engine says 0 for it.
        let name = if is_vertical { "VLOOKUP" } else { "HLOOKUP" };
        let answer = self.ask(&call(name, args.to_vec()), at)?;
        if number_of(&answer) == Some(0.0) {
            let one = literal(LiteralValue::Number(1.0));
            let place = self.ask(&call("MATCH", vec![literal(what), keys.range(), one]), at)?;
            if let Some(n) = number_of(&place) {
                return Ok(Some(literal(self.read(&self.place(&found, n as u32).node(), at)?)));
            }
        }
        Ok(Some(literal(answer)))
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
        let counter = Counter {
            ask: &|question| self.ask(question, at),
            used: self.used,
            dates: self.dates,
            steps: Cell::new(0),
        };
        let one = |asked: &[ASTNode]| match counter.answer(name, asked) {
            Ok(answer) => Ok(answer),
            Err(Uncounted::Engine(e)) => Err(e),
            Err(Uncounted::Unanswered(why)) => Ok(Some(unanswered(why))),
        };
        let Some((i, rows)) = several else {
            return Ok(one(&asked)?.map(literal));
        };
        // Several criteria in one argument are asked one after the other.
        let mut answers = Vec::with_capacity(rows.len());
        for row in rows {
            let mut line = Vec::with_capacity(row.len());
            for criterion in row {
                asked[i] = literal(criterion);
                match one(&asked)? {
                    Some(answer) => line.push(answer),
                    None => return Ok(None),
                }
            }
            answers.push(line);
        }
        Ok(Some(literal(LiteralValue::Array(answers))))
    }

    /// `SUM` and `AVERAGE`. Where the last number takes nearly all of the sum before it away, what
    /// is left is 0 to Excel, and to the engine the last digits of both.
    fn sum(&self, name: &str, args: &[ASTNode], at: At) -> Result<LiteralValue, ExcelError> {
        let answer = self.ask(&call(name, args.to_vec()), at)?;
        let Some(n) = number_of(&answer).filter(|n| *n != 0.0 && n.abs() < 1.0) else {
            return Ok(answer);
        };
        let total = match name {
            "AVERAGE" => {
                n * number_of(&self.ask(&call("COUNT", args.to_vec()), at)?).unwrap_or(1.0)
            }
            _ => n,
        };
        for arg in args.iter().rev() {
            let held = match Block::of(arg) {
                Some(block) => self.held(&block),
                None => arg.clone(),
            };
            if let Some(last) = last_number(&self.read(&held, at)?, Block::of(arg).is_some()) {
                let is_nothing = vanishes(total - last, total);
                return Ok(if is_nothing { LiteralValue::Number(0.0) } else { answer });
            }
        }
        Ok(answer)
    }
}

/// The last number `SUM` adds of one argument. In cells a truth value is none.
fn last_number(value: &LiteralValue, is_cells: bool) -> Option<f64> {
    match value {
        LiteralValue::Array(rows) => rows.iter().flatten().rev().find_map(number_of),
        LiteralValue::Boolean(b) if !is_cells => Some(f64::from(u8::from(*b))),
        other => number_of(other),
    }
}

fn error(kind: ExcelErrorKind) -> ASTNode {
    literal(LiteralValue::Error(ExcelError::new(kind)))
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
