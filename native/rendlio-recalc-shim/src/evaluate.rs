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
//! `INDEX` below the last used row finds an empty cell. So a call comes back as values or as cells
//! ([`Given`]), and a lookup looks at the cell it found.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`).

use std::sync::atomic::{AtomicU64, Ordering};

use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_eval::interpreter::Interpreter;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};
use formualizer_workbook::Workbook;

use crate::calculate::Open;
use crate::cells::{Block, Book, Cells, Passed};
use crate::corrections::{
    answer, call, error, expand, filled, is_excels, literal, near, number_of, pairwise, raised,
    take_unanswered, to_logical, to_number, unanswered, vanishes, LATER, PREFIX,
};
use crate::criteria;
use crate::functions;
use crate::given::{size_of_all, Given, List};
use crate::intersect::{place, ONE_OF};
use crate::lookup::{self, Line, Way};
use crate::reanchor::{children, map_children, reanchor, shift_reference};
use crate::shape::{shape, takes_all, Shape};
use crate::shown::{Shown, SHOWN};

/// How much work the rules of one workbook may be, or its cells, where 1 is a cell that a sum adds up. It takes about
/// a minute, and a conversion ends after five. A rule over 5,000 cells that looks at all
/// of them for each is a sixth of it. Past it a rule is refused by name, which is better than no PDF.
pub const MOST: u64 = 2_000_000_000;

const TOO_MUCH: &str = "more cells to read than the formulas of a workbook may";

/// What a rule may be whatever the others were.
pub const LEAST: u64 = MOST / 100;

/// How many cells the engine goes over for one question, the empty ones among them. It keeps something
/// for each, and a file says a sheet of 17,179,869,184 cells with a single one in its last row and column.
pub const WIDEST: u64 = 50_000_000;

/// A value that is handed to a function or to an operator,
const HANDED: u64 = 3;
/// a cell that is held against a criterion, or a hundred characters that one with `*` goes through,
const HELD: u64 = 5;
/// a call that is written out once for each cell,
const WRITTEN: u64 = 30;
/// a question to the engine,
const ASKED: u64 = 150;
/// and a value that is written into one.
const TOLD: u64 = 40;

/// One sheet of a loaded workbook, to evaluate expressions on.
pub struct Sheet<'a> {
    pub wb: &'a Workbook,
    /// The names of all sheets, and which one it is.
    pub sheets: &'a [String],
    pub number: usize,
    pub book: &'a Book,
    pub dates: DateSystem,
    /// What `TEXT` writes, where the cells themselves are calculated ([`crate::calculate`]). The engine
    /// holds none of them then, and is given what stands in a cell in place of its address.
    pub shown: Option<&'a Shown>,
    /// The cells without a result yet, where this formula may come upon one ([`crate::calculate`]).
    pub open: Option<&'a Open>,
    /// The work so far, of this rule and of all of the workbook.
    pub spent: [&'a AtomicU64; 2],
}

/// The totals of `AGGREGATE` by their number; `SUBTOTAL` has the first eleven. Two are not known.
const TOTALS: [&str; 19] = [
    "AVERAGE",
    "COUNT",
    "COUNTA",
    "MAX",
    "MIN",
    "PRODUCT",
    "STDEV",
    "STDEVP",
    "SUM",
    "VAR",
    "VARP",
    "MEDIAN",
    "MODE",
    "LARGE",
    "SMALL",
    "PERCENTILE",
    "QUARTILE",
    "",
    "",
];

/// Why there is no value.
pub enum Failure {
    /// The engine failed in a way that is none of Excel's errors.
    Engine(String),
    /// Excel reads the values that came up in a way nothing here reproduces.
    Unanswered(&'static str),
}

/// The evaluated cell, and how far down and across the references of the tree move for it.
#[derive(Clone, Copy)]
pub struct At {
    pub row: u32,
    pub col: u32,
    pub moved: (i64, i64),
}

impl Sheet<'_> {
    fn is_calculated(&self) -> bool {
        self.shown.is_some()
    }

    /// The value of `tree` at one cell: of several the top-left one.
    pub fn value(&self, tree: &ASTNode, at: At) -> Result<LiteralValue, Failure> {
        self.answered(|| Ok(self.reduce(tree, at)?.first()))
    }

    /// All values of `tree`, an array formula over several cells.
    pub fn values(&self, tree: &ASTNode, at: At) -> Result<Given, Failure> {
        self.answered(|| self.reduce(tree, at))
    }

    /// `tree` with every part that is the same for all cells of a rule computed once.
    pub fn settled(&self, tree: &ASTNode) -> ASTNode {
        if is_leaf(tree) {
            return tree.clone();
        }
        if !moves(tree) {
            // A part without an answer stays as it is: the rule may never ask for it.
            let anywhere = At { row: 1, col: 1, moved: (0, 0) };
            match self.answered(|| self.reduce(tree, anywhere)) {
                // Several values where the parse saw one stay as they are written, to be seen again.
                Ok(given) if !given.is_several() || shape(tree) != Shape::One => {
                    return given.node()
                }
                _ => {}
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

    /// Counts work, and ends the evaluation where it is too much. Most is counted before it is done, and
    /// after it only what is over in one pass through some cells. It is counted and not timed, so that
    /// the same workbook always gives the same PDF.
    fn spend(&self, count: usize, weight: u64) -> Result<(), ExcelError> {
        let work = count as u64 * weight;
        let [by_rule, by_all] =
            self.spent.map(|so_far| so_far.fetch_add(work, Ordering::Relaxed) + work);
        if by_rule > LEAST && by_all > MOST {
            unanswered(TOO_MUCH);
            return Err(ExcelError::new(ExcelErrorKind::Cancelled));
        }
        Ok(())
    }

    /// One question, its arguments being values and references.
    fn ask(&self, question: &ASTNode, at: At) -> Result<LiteralValue, ExcelError> {
        self.spend(1, ASKED)?;
        let wb = self.wb.engine();
        let at = formualizer_eval::Coord::from_excel(at.row, at.col, true, true);
        let name = &self.sheets[self.number];
        let id = wb.sheet_id(name).unwrap_or_default();
        // The evaluated cell is the origin, so `ROW()` and `COLUMN()` answer for it, and nothing is
        // written into the model.
        let cell = formualizer_eval::CellRef::new(id, at);
        match Interpreter::new_with_cell(wb, name, cell).evaluate_ast(question) {
            // Excel has no number past the last one.
            Ok(value) => Ok(match value.into_literal() {
                LiteralValue::Number(n) if !n.is_finite() => error(ExcelErrorKind::Num),
                LiteralValue::Number(n) if n.is_subnormal() => LiteralValue::Number(0.0),
                other => other,
            }),
            // Some of the engine's functions report an error as a value and some as a failed call;
            // Excel knows only the first.
            Err(e) if is_excels(e.kind) => Ok(LiteralValue::Error(e)),
            Err(e) => Err(e),
        }
    }

    /// The engine's answer to a call. It goes over a range to the last row that is used and over every
    /// column that is named. What passes over an empty cell is handed only the part that holds something.
    fn called(&self, name: &str, mut given: Vec<Given>, at: At) -> Result<Given, ExcelError> {
        if matches!(
            name,
            "SUM" | "MIN" | "MAX" | "AVERAGE" | "COUNT" | "COUNTA" | "MEDIAN" | "LARGE" | "SMALL"
        ) {
            to_the_last(&mut given);
        }
        let args = given.into_iter().enumerate();
        let args: Vec<Given> = args.map(|(i, given)| self.handed(name, i, given)).collect();
        // Of these the engine looks at the size alone.
        if !matches!(name, "ROW" | "COLUMN" | "ROWS" | "COLUMNS") {
            no_wider(&args, WIDEST)?;
        }
        let is_list = |given: &&Given| matches!(given, Given::List(_));
        self.spend(args.iter().filter(is_list).map(Given::count).sum(), TOLD)?;
        self.ask(&call(name, args.into_iter().map(Given::node).collect()), at).map(Given::of)
    }

    /// `given` as the engine can read it for argument `at` of `name`.
    fn handed(&self, name: &str, at: usize, given: Given) -> Given {
        match given {
            Given::Cells(cells) if self.is_calculated() => match name {
                // They look at the address.
                "ROW" | "COLUMN" | "ROWS" | "COLUMNS" | "ISREF" => Given::Cells(cells),
                _ if takes_all(name, at) => {
                    let is_count = name == "COUNT";
                    let is_read = |v: &LiteralValue| match v {
                        LiteralValue::Text(_) | LiteralValue::Boolean(_) => false,
                        LiteralValue::Error(_) => !is_count,
                        _ => true,
                    };
                    let all = cells.filled().map(|(_, _, v)| v);
                    as_list(all.filter(|v| is_read(v)).cloned().collect())
                }
                _ if cells.block.is_one() => Given::One(cells.at(0, 0).clone()),
                _ => Given::Cells(cells),
            },
            other => other,
        }
    }

    /// The cells of a reference. `None` where no sheet has its name.
    fn cells(&self, block: Block) -> Option<Cells> {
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

    /// What `node` comes to at one cell.
    fn reduce(&self, node: &ASTNode, at: At) -> Result<Given, ExcelError> {
        crate::work::add(1);
        let (down, across) = at.moved;
        match &node.node_type {
            ASTNodeType::Omitted => Ok(Given::Omitted),
            ASTNodeType::Literal(LiteralValue::Array(rows)) => Ok(Given::List(List::of(rows))),
            ASTNodeType::Literal(value) => Ok(Given::One(value.clone())),
            ASTNodeType::Reference { reference, .. } => {
                let block = Block::of(&shift_reference(reference, down, across));
                match block.and_then(|block| self.cells(block)) {
                    Some(cells) => Ok(Given::Cells(cells)),
                    None => self.ask(&reanchor(node, down, across), at).map(Given::of),
                }
            }
            ASTNodeType::Array(rows) => {
                let columns = rows.first().map_or(0, Vec::len);
                self.spend(rows.len() * columns, WRITTEN)?;
                let mut values = Vec::with_capacity(rows.len() * columns);
                for part in rows.iter().flatten() {
                    values.push(filled(&self.reduce(part, at)?.value()));
                }
                Ok(Given::List(List { rows: rows.len(), columns, values }))
            }
            ASTNodeType::Function { name, args } => self.function(name, args, at),
            _ => self.operator(node, at),
        }
    }

    fn operator(&self, node: &ASTNode, at: At) -> Result<Given, ExcelError> {
        let sides = children(node).into_iter().map(|side| self.reduce(side, at));
        let sides = sides.collect::<Result<Vec<_>, _>>()?;
        self.spend(sides.iter().map(Given::spread_size).sum(), HANDED)?;
        match &node.node_type {
            ASTNodeType::BinaryOp { op, .. } | ASTNodeType::UnaryOp { op, .. }
                if matches!(op.as_str(), "+" | "-" | "*" | "/" | "^" | "%") =>
            {
                self.counted(op, sides, at)
            }
            _ => {
                let mut sides = sides.into_iter().map(Given::node);
                let question = map_children(node, &mut |_| sides.next().expect("one for each"));
                self.ask(&question, at).map(Given::of)
            }
        }
    }

    /// The engine's answer to an operator that counts. It works pair by pair, and all pairs go to the
    /// engine in one row ([`List`]).
    fn counted(&self, op: &str, sides: Vec<Given>, at: At) -> Result<Given, ExcelError> {
        if self.is_calculated() && op == "^" {
            return Ok(raised(&sides));
        }
        let (rows, columns) = size_of_all(&sides);
        let is_list = sides.iter().any(Given::is_several);
        let mut sides = sides.into_iter().map(|side| match side {
            several if several.is_several() => {
                literal(LiteralValue::Array(vec![several.spread(rows, columns)]))
            }
            Given::Cells(cells) if self.is_calculated() => literal(cells.at(0, 0).clone()),
            other => other.node(),
        });
        let (op, first) = (op.to_string(), Box::new(sides.next().expect("one side at least")));
        let question = ASTNode::new(
            match sides.next() {
                Some(right) => ASTNodeType::BinaryOp { op, left: first, right: Box::new(right) },
                None => ASTNodeType::UnaryOp { op, expr: first },
            },
            None,
        );
        Ok(match self.ask(&question, at)? {
            LiteralValue::Array(answer) if is_list => {
                Given::List(List { rows, columns, values: answer.concat() })
            }
            other => Given::of(other),
        })
    }

    fn function(&self, name: &str, args: &[ASTNode], at: At) -> Result<Given, ExcelError> {
        match (name, args) {
            ("IF", [condition, branches @ ..]) => {
                let condition = self.reduce(condition, at)?;
                let truth = match condition.value() {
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
                        Some(s) if s == i => Given::One(LiteralValue::Empty),
                        _ => self.reduce(branch, at)?,
                    });
                }
                return self.called(name, asked, at);
            }
            ("CHOOSE", [pick, choices @ ..]) => {
                return Ok(match self.whole_number(&self.reduce(pick, at)?, false) {
                    Ok(n) if n >= 1.0 && n <= choices.len() as f64 => {
                        return self.reduce(&choices[n as usize - 1], at)
                    }
                    Ok(_) => Given::One(error(ExcelErrorKind::Value)),
                    Err(e) => Given::One(e),
                });
            }
            // Of one value and several to stand in for it, only one of the two is asked.
            ("IFERROR" | "IFNA", [of, instead])
                if shape(of) == Shape::One && shape(instead) != Shape::One =>
            {
                return match self.reduce(of, at)?.value() {
                    LiteralValue::Error(e)
                        if e.kind == ExcelErrorKind::Na
                            || name == "IFERROR" && is_excels(e.kind) =>
                    {
                        self.reduce(instead, at)
                    }
                    LiteralValue::Empty => {
                        Ok(Given::One(unanswered("an empty cell with a range to stand in for it")))
                    }
                    value => Ok(Given::One(value)),
                };
            }
            ("IFS", pairs) if pairs.len() % 2 == 0 => {
                for pair in pairs.chunks(2) {
                    let condition = self.reduce(&pair[0], at)?.value();
                    match to_truth(&condition) {
                        Ok(true) => return self.reduce(&pair[1], at),
                        Ok(false) => {}
                        Err(e) => return Ok(Given::One(e)),
                    }
                }
                return Ok(Given::One(error(ExcelErrorKind::Na)));
            }
            ("SWITCH", [of, rest @ ..]) if rest.len() > 1 => {
                let of = self.reduce(of, at)?;
                if let e @ LiteralValue::Error(_) = of.value() {
                    return Ok(Given::One(e));
                }
                for pair in rest.chunks(2) {
                    let [one, result] = pair else {
                        return self.reduce(&pair[0], at);
                    };
                    let one = self.reduce(one, at)?;
                    let has_nothing = |given: &Given| given.first() == LiteralValue::Empty;
                    if has_nothing(&one) != has_nothing(&of) {
                        return Ok(Given::One(unanswered(
                            "an empty cell among the cases of SWITCH",
                        )));
                    }
                    match answer("RENDLIO.EQ", vec![of.clone(), one], self.dates).value() {
                        LiteralValue::Boolean(true) => return self.reduce(result, at),
                        LiteralValue::Boolean(false) => {}
                        other => return Ok(Given::One(other)),
                    }
                }
                return Ok(Given::One(error(ExcelErrorKind::Na)));
            }
            ("AGGREGATE", [which, passes, ranges @ ..]) if !ranges.is_empty() => {
                let mut asked = vec![self.reduce(which, at)?, self.reduce(passes, at)?];
                for range in ranges {
                    asked.push(self.reduce(range, at)?);
                }
                if let Some(answer) = functions::without_cells(name, &asked, self.dates) {
                    return Ok(Given::One(answer));
                }
                let ranges = asked.split_off(2);
                return self.aggregate(&asked[0], &asked[1], ranges, at);
            }
            ("SUBTOTAL", [which, ranges @ ..]) => {
                let mut asked = vec![self.reduce(which, at)?];
                for range in ranges {
                    asked.push(self.reduce(range, at)?);
                }
                if let Some(answer) = functions::without_cells(name, &asked, self.dates) {
                    return Ok(Given::One(answer));
                }
                let ranges = asked.split_off(1);
                return self.subtotal(&asked[0], ranges, at);
            }
            (SHOWN, [value, format]) => {
                let given = [self.reduce(value, at)?, self.reduce(format, at)?];
                self.spend(given.iter().map(Given::spread_size).sum(), HANDED)?;
                let text = |v: &LiteralValue, format: &LiteralValue| match self.shown {
                    Some(shown) => shown.text(v, format, self.dates),
                    None => unanswered("a text of a cell that is not calculated"),
                };
                return Ok(pairwise(&given, text));
            }
            (ONE_OF, [of]) => return Ok(self.one_of(self.reduce(of, at)?, at)),
            _ => {}
        }

        let plain = name.strip_prefix(LATER).unwrap_or(name);
        let mut asked = Vec::with_capacity(args.len());
        for (i, arg) in args.iter().enumerate() {
            let given = self.reduce(arg, at)?;
            if self.is_calculated() && functions::is_unknown_of(plain, &given) {
                return Ok(Given::One(unanswered("a kind of argument this function seldom has")));
            }
            let is_one = !plain.starts_with(PREFIX) && !takes_all(plain, i);
            if is_one && given.is_several() && shape(arg) == Shape::One {
                return Ok(Given::One(given.value()));
            }
            asked.push(given);
        }
        if let Some(name) = name.strip_prefix(LATER) {
            // The references among the arguments have moved already.
            let written = expand(name, asked.into_iter().map(Given::node).collect());
            return self.reduce(&written, At { moved: (0, 0), ..at });
        }
        if let Some(answer) = functions::without_cells(name, &asked, self.dates) {
            return Ok(Given::One(answer));
        }
        if matches!(name, "SUM" | "AVERAGE" | "MIN" | "MAX" | "MEDIAN") && has_two_errors(&asked) {
            return Ok(Given::One(unanswered("one of two errors")));
        }
        let is_choice = matches!(name, "RENDLIO.AND" | "RENDLIO.OR" | "RENDLIO.XOR" | "SUMPRODUCT");
        if self.is_calculated() && is_choice && functions::is_torn(&asked) {
            return Ok(Given::One(error(ExcelErrorKind::Value)));
        }
        let weight = match name {
            "SUM" | "AVERAGE" | "RANK" => 1,
            // Of a range they look at its size, or say themselves what they look at.
            "ROW" | "COLUMN" | "ROWS" | "COLUMNS" | "INDEX" | "MATCH" | "VLOOKUP" | "HLOOKUP"
            | "COUNTIF" | "COUNTIFS" | "SUMIF" | "SUMIFS" => 0,
            _ => HANDED,
        };
        // Those that go over a range cell by cell make a value of an empty one too.
        let is_spread = name.starts_with(PREFIX)
            && !matches!(
                name,
                "RENDLIO.AND"
                    | "RENDLIO.OR"
                    | "RENDLIO.NUMBERS"
                    | "RENDLIO.COUNTED"
                    | "RENDLIO.GIVEN"
            );
        let size = if is_spread { Given::spread_size } else { Given::count };
        self.spend(asked.iter().map(size).sum(), weight)?;
        if name.starts_with(PREFIX) {
            return Ok(self.corrected(name, asked));
        }
        if name == "SUMPRODUCT" {
            return self.product(asked, at);
        }
        self.answered_with(name, asked, at)
    }

    /// What `name` makes of values and cells: said here, or asked of the engine.
    fn answered_with(&self, name: &str, asked: Vec<Given>, at: At) -> Result<Given, ExcelError> {
        if self.is_calculated() {
            if let Some(error) = functions::first_error(name, &asked) {
                return Ok(Given::One(error));
            }
        }
        let own = self.with_values(name, &asked);
        let own = own.or_else(|| functions::of_numbers(name, &asked).map(Given::One));
        let own = match own {
            None if self.is_calculated() => {
                functions::answer(name, &asked, self.dates).map(Given::One)
            }
            own => own,
        };
        match own {
            Some(own) => Ok(own),
            None => self.called(name, asked, at),
        }
    }

    /// One of the functions in [`crate::corrections`].
    fn corrected(&self, name: &str, mut given: Vec<Given>) -> Given {
        match name {
            // What `SUM` reads of computed values; of a reference it reads the cells itself.
            "RENDLIO.NUMBERS" | "RENDLIO.COUNTED" | "RENDLIO.GIVEN"
                if matches!(given[0], Given::Cells(_)) =>
            {
                return given.swap_remove(0)
            }
            // Both pass over a text in a cell.
            "RENDLIO.AND" | "RENDLIO.OR" => {}
            // To the others a cell is what is in it.
            _ => {
                for one in &mut given {
                    if matches!(one, Given::Cells(cells) if cells.block.is_cell) {
                        *one = Given::One(one.first());
                    }
                }
            }
        }
        answer(name, given, self.dates)
    }

    /// `SUBTOTAL`: one of eleven functions over cells, without those that hold a subtotal themselves and,
    /// from 101 on or under a filter, without hidden rows.
    fn subtotal(&self, which: &Given, ranges: Vec<Given>, at: At) -> Result<Given, ExcelError> {
        let which = match self.place(which) {
            Ok(which) => which,
            Err(e) => return Ok(Given::One(e)),
        };
        if ranges.iter().any(|range| !matches!(range, Given::Cells(_))) {
            return Ok(Given::One(unanswered("a subtotal of something else than cells")));
        }
        let without_hidden = which > 100.0;
        let place = if without_hidden { which - 100.0 } else { which };
        if !(1.0..=11.0).contains(&place) {
            return Ok(Given::One(error(ExcelErrorKind::Value)));
        }
        let counted =
            self.not_passed(&ranges, true, &|passed| without_hidden || passed.is_filtered);
        self.total(TOTALS[place as usize - 1], counted, None, at)
    }

    /// `AGGREGATE`: the same and eight more, and `passes` says what it passes over: hidden rows, errors,
    /// other totals. A filter makes no difference to it.
    fn aggregate(
        &self,
        which: &Given,
        passes: &Given,
        mut ranges: Vec<Given>,
        at: At,
    ) -> Result<Given, ExcelError> {
        let value = || Ok(Given::One(error(ExcelErrorKind::Value)));
        let passes = if matches!(passes, Given::Omitted) { Ok(0.0) } else { self.place(passes) };
        let (which, passes) = match (self.place(which), passes) {
            (Ok(which), Ok(passes)) => (which, passes),
            (Err(e), _) | (_, Err(e)) => return Ok(Given::One(e)),
        };
        if !(1.0..=19.0).contains(&which) || !(0.0..=7.0).contains(&passes) {
            return value();
        }
        let (which, passes) = (which as usize, passes as u32);
        // From the fourteenth on the last one says which number, and the numbers may be computed.
        let nth = if which < 14 { None } else { ranges.pop().filter(|_| ranges.len() == 1) };
        if which >= 14 && nth.is_none()
            || which < 14 && ranges.iter().any(|r| !matches!(r, Given::Cells(_)))
        {
            return value();
        }
        if nth.as_ref().is_some_and(Given::is_several) {
            return Ok(Given::One(unanswered("several places at once")));
        }
        let mut counted = self.not_passed(&ranges, passes < 4, &|_| passes & 1 == 1);
        if matches!(passes, 2 | 3 | 6 | 7) {
            counted.retain(|v| !matches!(v, LiteralValue::Error(_)));
        }
        self.total(TOTALS[which - 1], counted, nth, at)
    }

    /// Which of its totals is asked for.
    fn place(&self, which: &Given) -> Result<f64, LiteralValue> {
        match to_number(&to_logical(&which.value()), self.dates, false) {
            LiteralValue::Boolean(b) => Ok(f64::from(u8::from(b))),
            other => number_of(&other).map(f64::trunc).ok_or(other),
        }
    }

    /// What is in `ranges` and not in a cell that is passed over: one with a total in it where
    /// `are_totals_passed`, and one in a hidden row where `are_hidden_passed` says so of its sheet.
    fn not_passed(
        &self,
        ranges: &[Given],
        are_totals_passed: bool,
        are_hidden_passed: &dyn Fn(&Passed) -> bool,
    ) -> Vec<LiteralValue> {
        let mut counted = Vec::new();
        for range in ranges {
            let cells = match range {
                Given::Cells(cells) => cells,
                Given::List(list) => {
                    counted.extend_from_slice(&list.values);
                    continue;
                }
                Given::Omitted => continue,
                Given::One(value) => {
                    counted.push(value.clone());
                    continue;
                }
            };
            let sheet = match &cells.block.sheet {
                Some(name) => self.sheets.iter().position(|s| s == name),
                None => Some(self.number),
            };
            let passed = sheet.and_then(|sheet| self.book.passed.get(sheet));
            for (down, across, v) in cells.filled() {
                let (row, col) = (cells.block.top + down, cells.block.left + across);
                let is_passed = passed.is_some_and(|p| {
                    are_totals_passed && p.subtotals.contains(&(row, col))
                        || are_hidden_passed(p) && p.hidden_rows.contains(&row)
                });
                if !is_passed {
                    counted.push(v.clone());
                }
            }
        }
        counted
    }

    /// One of [`TOTALS`] of `counted`.
    fn total(
        &self,
        name: &str,
        mut counted: Vec<LiteralValue>,
        nth: Option<Given>,
        at: At,
    ) -> Result<Given, ExcelError> {
        if name.is_empty() {
            return Ok(Given::One(unanswered("a total of this kind")));
        }
        if name == "COUNTA" {
            return Ok(Given::One(LiteralValue::Number(counted.len() as f64)));
        }
        let is_read = |v: &LiteralValue| {
            number_of(v).is_some() || name != "COUNT" && matches!(v, LiteralValue::Error(_))
        };
        counted.retain(is_read);
        let mut asked = vec![as_list(counted)];
        if let Some(nth) = nth {
            asked.push(Given::One(match self.place(&nth) {
                Ok(_) => to_number(&nth.value(), self.dates, false),
                Err(e) => return Ok(Given::One(e)),
            }));
        }
        self.answered_with(name, asked, at)
    }

    /// `SUMPRODUCT`, to which a truth value and a text are 0. The engine multiplies, and what it makes
    /// of the cells of a sheet it adds up too.
    fn product(&self, mut asked: Vec<Given>, at: At) -> Result<Given, ExcelError> {
        let is_same = |given: &Given| given.size() == asked[0].size();
        // One cell is not several, and with nothing in it no number either.
        let is_nothing = |given: &Given| match given {
            Given::Cells(cells) => cells.block.is_one() && given.first() == LiteralValue::Empty,
            Given::One(value) => *value == LiteralValue::Empty,
            _ => false,
        };
        if !asked.iter().all(is_same) || asked.iter().any(is_nothing) {
            if self.is_calculated() && functions::first_error("", &asked).is_some() {
                return Ok(Given::One(unanswered("one of two errors")));
            }
            return Ok(Given::One(error(ExcelErrorKind::Value)));
        }
        // What is after the last cell with something in it is 0. Of the others a value is made of each, and
        // ten million of them are a gigabyte.
        to_the_last(&mut asked);
        no_wider(&asked, WIDEST / 5)?;
        let is_plain = |given: &Given| matches!(given, Given::Cells(cells) if !cells.has_odd());
        if !self.is_calculated() && asked.iter().all(is_plain) {
            return self.called("SUMPRODUCT", asked, at);
        }
        self.spend(asked.iter().map(Given::spread_size).sum(), HANDED)?;
        let zeroed = |given| answer("RENDLIO.ZEROED", vec![given], self.dates);
        let mut product = zeroed(asked.remove(0));
        for given in asked {
            product = self.counted("*", vec![product, zeroed(given)], at)?;
        }
        // Whatever is left of amounts that balance stays, other than in `SUM`.
        let (rows, columns) = product.size();
        let mut total = 0.0;
        for v in product.spread(rows, columns) {
            match number_of(&v) {
                Some(n) => total += n,
                None => return Ok(Given::One(v)),
            }
        }
        let is_number = f64::is_finite(total);
        Ok(Given::One(if is_number {
            LiteralValue::Number(total)
        } else {
            error(ExcelErrorKind::Num)
        }))
    }

    /// The calls that are not simply asked. `None` where the engine's own answer is Excel's.
    fn with_values(&self, name: &str, given: &[Given]) -> Option<Given> {
        let block = |i: usize| match given.get(i) {
            Some(Given::Cells(cells)) => Some(&cells.block),
            _ => None,
        };
        match name {
            "INDEX" => Some(self.index(block(0)?, &given[1..])),
            "MATCH" => {
                let among = given.get(1)?;
                let line = match Line::of(among) {
                    Some(line) => line,
                    // Nothing is found among several rows and columns, nor in a value that is no cell's.
                    None => {
                        let asked = [given[0].value(), among.first()].map(|v| to_logical(&v));
                        let is_error = |v: &LiteralValue| matches!(v, LiteralValue::Error(_));
                        let one = match asked {
                            [what, _] if is_error(&what) => what,
                            [_, among] if !given[1].is_several() => {
                                to_number(&among, self.dates, false)
                            }
                            _ => LiteralValue::Empty,
                        };
                        let none = error(ExcelErrorKind::Na);
                        return Some(Given::One(if is_error(&one) { one } else { none }));
                    }
                };
                let way = match given.get(2).map_or(Ok(1.0), |way| self.sign(way)) {
                    Ok(n) if n > 0.0 => Way::Rising,
                    Ok(n) if n < 0.0 => Way::Falling,
                    Ok(_) => Way::None,
                    Err(e) => return Some(Given::One(e)),
                };
                Some(Given::One(match self.find(&line, &given[0], way) {
                    Ok(i) => LiteralValue::Number(f64::from(i) + 1.0),
                    Err(e) => e,
                }))
            }
            "VLOOKUP" | "HLOOKUP" => self.lookup(name == "VLOOKUP", given, block(1)?),
            "LOOKUP" => {
                let keys = given.get(1)?;
                let results = given.get(2).unwrap_or(keys);
                let is_line = |given: &Given| given.size().0 == 1 || given.size().1 == 1;
                if !is_line(keys) || !is_line(results) {
                    return Some(Given::One(unanswered("a lookup in several rows and columns")));
                }
                Some(match self.find(&Line::of(keys)?, &given[0], Way::Rising) {
                    Ok(i) => {
                        let (rows, columns) = results.size();
                        let (i, j) = if columns == 1 { (i as usize, 0) } else { (0, i as usize) };
                        match results {
                            // It goes on past the end of them.
                            Given::Cells(cells) => {
                                self.part(&cells.block, (i as u32, j as u32), (1, 1))
                            }
                            _ if i >= rows || j >= columns => Given::One(error(ExcelErrorKind::Na)),
                            other => Given::One(other.at(i, j)?.clone()),
                        }
                    }
                    Err(e) => Given::One(e),
                })
            }
            "XLOOKUP" | "XMATCH" => {
                let is_lookup = name == "XLOOKUP";
                let modes = if is_lookup { 4 } else { 2 };
                let mode = |at: usize, usual: f64| match given.get(at) {
                    None | Some(Given::Omitted) => Some(usual),
                    Some(one) => number_of(&one.first()).map(f64::trunc),
                };
                let (matching, way) = (mode(modes, 0.0)?, mode(modes + 1, 1.0)?);
                let place = match lookup::newer(given, matching, way) {
                    Ok(place) => place,
                    Err(e) => return Some(Given::One(e)),
                };
                let Some(place) = place else {
                    return Some(match given.get(3) {
                        Some(none) if is_lookup && !matches!(none, Given::Omitted) => none.clone(),
                        _ => Given::One(error(ExcelErrorKind::Na)),
                    });
                };
                if !is_lookup {
                    return Some(Given::One(LiteralValue::Number(f64::from(place) + 1.0)));
                }
                let (results, keys) = (given.get(2)?, given.get(1)?.size());
                let (rows, columns) = results.size();
                let is_upright = keys.1 == 1;
                if if is_upright { rows != keys.0 } else { columns != keys.1 } {
                    return Some(Given::One(error(ExcelErrorKind::Value)));
                }
                match results {
                    Given::Cells(cells) => {
                        let (from, size) = if is_upright {
                            ((place, 0), (1, columns as u32))
                        } else {
                            ((0, place), (rows as u32, 1))
                        };
                        Some(self.part(&cells.block, from, size))
                    }
                    _ => Some(Given::One(unanswered("a lookup whose results are computed"))),
                }
            }
            "RANK.AVG" => {
                let Given::Cells(among) = given.get(1)? else {
                    return None;
                };
                let first = self.rank(given, among);
                if let LiteralValue::Error(_) = first {
                    return Some(Given::One(first));
                }
                let what = given[0].value();
                let ties = among.filled().filter(|(_, _, v)| number_of(v) == number_of(&what));
                Some(Given::One(match number_of(&first) {
                    Some(n) => LiteralValue::Number(n + (ties.count() as f64 - 1.0) / 2.0),
                    None => first,
                }))
            }
            "COUNTIF" | "COUNTIFS" | "SUMIF" | "SUMIFS" | "AVERAGEIF" | "AVERAGEIFS" | "MAXIFS"
            | "MINIFS" => {
                let look = |cells| self.spend(cells, HELD).is_ok();
                criteria::answer(name, given, self.dates, |b| self.cells(b), look).map(Given::One)
            }
            "SUM" | "AVERAGE" => sum(name == "AVERAGE", given).map(Given::One),
            "COUNTA" | "COUNTBLANK"
                if self.is_calculated()
                    || matches!((name, given), ("COUNTBLANK", [Given::Cells(_)])) =>
            {
                Some(Given::One(LiteralValue::Number(held(name == "COUNTBLANK", given))))
            }
            "RANK" => match given.get(1)? {
                Given::Cells(among) => Some(Given::One(self.rank(given, among))),
                _ => None,
            },
            _ => None,
        }
    }

    /// `RANK`: one more than there are greater ones, or smaller ones. Numbers are equal to the last bit.
    fn rank(&self, given: &[Given], among: &Cells) -> LiteralValue {
        let what = match given[0].value() {
            LiteralValue::Boolean(b) => f64::from(u8::from(b)),
            LiteralValue::Empty => 0.0,
            other => match number_of(&other) {
                Some(n) => n,
                None => return other,
            },
        };
        let is_text = |way: &Given| matches!(way.first(), LiteralValue::Text(_));
        if self.is_calculated() && given.get(2).is_some_and(is_text) {
            return error(ExcelErrorKind::Value);
        }
        let is_rising = match given.get(2).map_or(Ok(0.0), |way| self.sign(way)) {
            Ok(n) => n != 0.0,
            Err(e) => return e,
        };
        let (mut before, mut is_there) = (0, false);
        for (_, _, v) in among.filled() {
            match number_of(v) {
                Some(n) if n == what => is_there = true,
                Some(n) => before += u32::from((n < what) == is_rising),
                None if matches!(v, LiteralValue::Error(_)) => return v.clone(),
                None => {}
            }
        }
        if is_there {
            LiteralValue::Number(f64::from(before) + 1.0)
        } else {
            error(ExcelErrorKind::Na)
        }
    }

    /// The last argument of a lookup or of `RANK`, of which only the sign matters.
    fn sign(&self, given: &Given) -> Result<f64, LiteralValue> {
        match to_number(&to_logical(&given.value()), self.dates, false) {
            LiteralValue::Boolean(b) => Ok(f64::from(u8::from(b))),
            other => number_of(&other).ok_or(other),
        }
    }

    /// A row or a column number, [`near`] a whole one, or a place in `CHOOSE`, which is cut.
    fn whole_number(&self, given: &Given, is_near: bool) -> Result<f64, LiteralValue> {
        let v = given.value();
        let v = if is_near { near(&v, self.dates) } else { to_number(&v, self.dates, false) };
        match v {
            LiteralValue::Boolean(b) => Ok(f64::from(u8::from(b))),
            other => number_of(&other).map(f64::floor).ok_or(other),
        }
    }

    /// The cell or the cells `INDEX` picks.
    fn index(&self, of: &Block, lines: &[Given]) -> Given {
        let picked = lines.iter().map(|line| self.whole_number(line, true));
        let picked = match picked.collect::<Result<Vec<_>, _>>() {
            Ok(picked) => picked,
            Err(e) => return Given::One(e),
        };
        let (row, column) = match picked[..] {
            [n] if of.rows == 1 => (1.0, n),
            [n] if of.columns == 1 => (n, 1.0),
            [n] if n < 0.0 => return Given::One(error(ExcelErrorKind::Value)),
            [_] => return Given::One(error(ExcelErrorKind::Ref)),
            [row, column] => (row, column),
            _ => return Given::One(error(ExcelErrorKind::Value)),
        };
        if row < 0.0 || column < 0.0 {
            return Given::One(error(ExcelErrorKind::Value));
        }
        if row > f64::from(of.rows) || column > f64::from(of.columns) {
            return Given::One(error(ExcelErrorKind::Ref));
        }
        // Row 0 is every row, column 0 every column.
        let along = |n: f64, all: u32| if n == 0.0 { (0, all) } else { (n as u32 - 1, 1) };
        let ((down, rows), (across, columns)) = (along(row, of.rows), along(column, of.columns));
        self.part(of, (down, across), (rows, columns))
    }

    /// A part of cells that stand on a sheet.
    fn part(&self, of: &Block, from: (u32, u32), size: (u32, u32)) -> Given {
        let part = of.part(from, size);
        if let Some(open) = self.open {
            let sheet =
                part.sheet.as_ref().and_then(|name| self.sheets.iter().position(|s| s == name));
            open.look(sheet.unwrap_or(self.number), &part);
        }
        Given::Cells(self.cells(part).expect("the sheet of the whole"))
    }

    /// The one value meant where a function hands back several to an ordinary formula: of cells the
    /// one beside it, of a list the first.
    fn one_of(&self, given: Given, at: At) -> Given {
        match given {
            Given::Cells(cells) if !cells.block.is_one() => {
                match place(&cells.block, (at.row, at.col)) {
                    Some(from) => self.part(&cells.block, from, (1, 1)),
                    None => Given::One(error(ExcelErrorKind::Value)),
                }
            }
            Given::List(list) => {
                Given::One(list.values.first().map_or(LiteralValue::Empty, filled))
            }
            one => one,
        }
    }

    /// Where a lookup finds something, or its answer.
    fn find(&self, line: &Line, what: &Given, way: Way) -> Result<u32, LiteralValue> {
        line.find(&what.value(), way, |cells| self.spend(cells, HELD).is_ok())
    }

    /// `VLOOKUP` and `HLOOKUP`. `None` leaves the answer, an error most likely, to the engine.
    fn lookup(&self, is_vertical: bool, given: &[Given], table: &Block) -> Option<Given> {
        let lines = if is_vertical { table.columns } else { table.rows };
        let line = match self.whole_number(given.get(2)?, true) {
            Ok(n) if n >= 1.0 && n <= f64::from(lines) => Ok(n as u32 - 1),
            // It looks first, and what it does not find is not there in no column either.
            Ok(n) if n < 1.0 => Err(ExcelErrorKind::Value),
            Ok(_) => Err(ExcelErrorKind::Ref),
            Err(_) if !self.is_calculated() => return None,
            Err(_) => return Some(Given::One(unanswered("a column number that is none"))),
        };
        let size = if is_vertical { (table.rows, 1) } else { (1, table.columns) };
        let keys = self.part(table, (0, 0), size);
        let way = match given.get(3).map_or(Ok(1.0), |way| self.sign(way)) {
            Ok(n) if n != 0.0 => Way::Rising,
            Ok(_) => Way::None,
            Err(e) => return Some(Given::One(e)),
        };
        Some(Given::One(match self.find(&Line::of(&keys)?, &given[0], way) {
            Err(e) => e,
            // An empty cell that is found is empty, and the engine says 0 for it.
            Ok(i) => {
                let line = match line {
                    Ok(line) => line,
                    Err(kind) => return Some(Given::One(error(kind))),
                };
                let place = if is_vertical { (i, line) } else { (line, i) };
                self.part(table, place, (1, 1)).first()
            }
        }))
    }
}

/// Ends the ranges, all of them alike, where the last of them holds something.
fn to_the_last(given: &mut [Given]) {
    let end = |given: &Given| match given {
        Given::Cells(cells) => (cells.depth(), cells.width()),
        other => (other.size().0 as u32, other.size().1 as u32),
    };
    let ends = given.iter().map(end);
    let (rows, columns) = ends.fold((1, 1), |all, one| (all.0.max(one.0), all.1.max(one.1)));
    for one in given {
        if let Given::Cells(cells) = one {
            cells.block.rows = cells.block.rows.min(rows);
            cells.block.columns = cells.block.columns.min(columns);
        }
    }
}

/// Refuses ranges of more than `most` cells, counted down to the last row that is used.
fn no_wider(given: &[Given], most: u64) -> Result<(), ExcelError> {
    let over = |given: &Given| match given {
        Given::Cells(cells) => u64::from(cells.depth()) * u64::from(cells.block.columns),
        _ => 0,
    };
    if given.iter().map(over).sum::<u64>() > most {
        unanswered(TOO_MUCH);
        return Err(ExcelError::new(ExcelErrorKind::Cancelled));
    }
    Ok(())
}

/// `COUNTA`: how many cells or values hold something, or `COUNTBLANK`: how many cells hold nothing or
/// an empty text.
fn held(is_blank: bool, given: &[Given]) -> f64 {
    let is_empty = |v: &LiteralValue| matches!(v, LiteralValue::Text(t) if t.is_empty());
    let of_each = given.iter().map(|one| match one {
        Given::Cells(cells) if is_blank => {
            let empty = cells.filled().filter(|(_, _, v)| is_empty(v)).count();
            cells.block.count() - (cells.count() - empty) as u64
        }
        Given::Cells(cells) => cells.count() as u64,
        Given::List(list) => list.values.len() as u64,
        Given::One(_) | Given::Omitted => 1,
    });
    of_each.sum::<u64>() as f64
}

/// Whether a condition holds, or the error that it is.
fn to_truth(condition: &LiteralValue) -> Result<bool, LiteralValue> {
    match to_logical(condition) {
        LiteralValue::Boolean(b) => Ok(b),
        LiteralValue::Empty => Ok(false),
        LiteralValue::Text(_) => Err(error(ExcelErrorKind::Value)),
        other => number_of(&other).map(|n| n != 0.0).ok_or(other),
    }
}

/// Values for a function that reads several. One by itself would be read as a value, and a text is
/// passed over.
fn as_list(mut values: Vec<LiteralValue>) -> Given {
    let nothing = LiteralValue::Text(String::new());
    values.resize(values.len().max(1) + 1, nothing);
    Given::List(List { rows: values.len(), columns: 1, values })
}

/// `SUM` and `AVERAGE`: the numbers one after the other, a range row by row. The engine adds a
/// column in another order, and what is left of amounts that balance is another number then.
/// Where the last number takes nearly all of the sum before it away, Excel says 0. `None` for a text
/// that is no cell's.
fn sum(is_mean: bool, given: &[Given]) -> Option<LiteralValue> {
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
    let number = LiteralValue::Number;
    for arg in given {
        let added = match arg {
            Given::Cells(cells) => add_all(&mut cells.filled().map(|(_, _, v)| v)),
            Given::List(list) => add_all(&mut list.values.iter()),
            Given::One(LiteralValue::Text(_)) => return None,
            Given::One(LiteralValue::Boolean(b)) => {
                add_all(&mut [number(f64::from(u8::from(*b)))].iter())
            }
            Given::One(LiteralValue::Empty) | Given::Omitted => add_all(&mut [number(0.0)].iter()),
            Given::One(v) => add_all(&mut [v.clone()].iter()),
        };
        if let Err(e) = added {
            return Some(e);
        }
    }
    let total = if vanishes(before, total) { 0.0 } else { total };
    Some(match (is_mean, count) {
        _ if !total.is_finite() => error(ExcelErrorKind::Num),
        (true, 0) => error(ExcelErrorKind::Div),
        (true, count) => number(total / f64::from(count)),
        (false, _) => number(total),
    })
}

/// Whether a `#VALUE!` stands before another error. It is the answer where it was one before, and not
/// where a text among the arguments has just become one.
fn has_two_errors(given: &[Given]) -> bool {
    let mut kinds = given.iter().filter_map(|one| match one {
        Given::One(LiteralValue::Error(e)) => Some(e.kind),
        _ => None,
    });
    kinds.next() == Some(ExcelErrorKind::Value) && kinds.any(|kind| kind != ExcelErrorKind::Value)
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
