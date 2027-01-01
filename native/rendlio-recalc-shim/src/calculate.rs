//! The formulas of a workbook, calculated one after the other — FS-11 §3.
//!
//! A cell is calculated once every cell it reads is, by the same reading of a formula that rules get
//! ([`crate::evaluate`]): what Excel makes of an array formula, after [`crate::intersect`] has said
//! which one cell of a range an ordinary formula means. So there is one evaluator, and what was
//! measured of it for rules holds for cells.
//!
//! **No saved result comes near it.** The snapshot this begins with holds the cells without a formula
//! and nothing else, and a cell nobody has calculated yet holds nothing. Either every formula of the
//! workbook gets its result or [`load`] and [`Calculation::calculate`] say why not (FS-11 §1
//! constraint 2).
//!
//! Formulas that are the same but for the row they stand in are kept once ([`Ready`]): a sheet of a
//! hundred thousand lines has a dozen of them.

use std::cell::Cell;
use std::collections::{BTreeSet, HashMap, HashSet};
use std::sync::atomic::AtomicU64;

use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};
use formualizer_workbook::Workbook;

use crate::cells::{Block, Book, Passed};
use crate::corrections::{correct, error, has_lost_digits, is_in_parentheses, literal, unanswered};
use crate::evaluate::{At, Failure, Sheet};
use crate::names::{self, Names};
use crate::reanchor::{children, map_children, reanchor, shift_reference, MAX_COL, MAX_ROW};
use crate::shown::{Shown, SHOWN};
use crate::tables::{self, Table};
use crate::{
    cell_name, intersect, parse_formula, preflight, shape, wire, write_value, Engine, ErrorSlot,
    ShimError, ERR_ENGINE, ERR_REFUSED, ERR_WIRE,
};

/// The longest text a cell can hold, in units of UTF-16.
const LONGEST_TEXT: usize = 32_767;

/// The most text the results of one workbook may be together, in bytes. A formula of twenty characters
/// can fill a million cells with 32,767 each.
const MOST_TEXT: usize = 1 << 28;

/// Where a cell stands: the number of its sheet, its row and its column.
type Place = (usize, u32, u32);

/// One formula as often as it stands in the workbook, written for the first of its cells.
struct Ready {
    /// What the engine is asked.
    tree: ASTNode,
    sheet: usize,
    row: u32,
    col: u32,
    /// Every reference whose cells it reads.
    reads: Vec<ReferenceType>,
    /// Whether it picks cells out of others with `INDEX`, and which only its values say.
    picks: bool,
    /// Its calls, as [`shape::calls`] says them, and how many cells hold it.
    calls: Vec<String>,
    uses: u32,
}

struct Formula {
    at: Place,
    ready: usize,
    /// How many rows and columns an array formula fills.
    size: Option<(u32, u32)>,
    is_dynamic: bool,
}

/// The formulas of one workbook, in the order they can be calculated in.
pub struct Calculation {
    engine: Workbook,
    sheets: Vec<String>,
    book: Book,
    dates: DateSystem,
    ready: Vec<Ready>,
    formulas: Vec<Formula>,
    order: Vec<usize>,
    done: usize,
    has_result: Vec<bool>,
    open: Open,
    /// The formula of every cell that gets a result, where a formula may have to ask for one.
    of: HashMap<Place, usize>,
    shown: Shown,
    /// The work so far, for the two counters the evaluator has.
    spent: [AtomicU64; 2],
    /// The text of all results so far, in bytes.
    written: Cell<usize>,
    pub(crate) last_error: ErrorSlot,
}

/// Something found in the formulas, with how often and where first.
#[derive(Default)]
struct Found<K>(Vec<(K, u32, Place)>, HashMap<K, usize>);

impl<K: Clone + Eq + std::hash::Hash> Found<K> {
    fn add(&mut self, what: K, at: Place) {
        self.add_several(what, 1, at);
    }

    fn add_several(&mut self, what: K, count: u32, at: Place) {
        match self.1.get(&what) {
            Some(i) => self.0[*i].1 += count,
            None => {
                self.1.insert(what.clone(), self.0.len());
                self.0.push((what, count, at));
            }
        }
    }
}

/// Why a formula cannot be calculated: the FS-11 §3.3 row, what it is about, and in words.
type Refusal = (u32, String, String);

/// Everything the formulas of a workbook are read with.
struct Reader<'a> {
    sheets: &'a [String],
    tables: &'a [Table],
    names: &'a Names,
    refusals: Found<Refusal>,
}

/// Reads a workbook and its formulas. What comes back beside them is the [`wire::MAGIC_FACTS`] answer.
pub(crate) fn load(e: &Engine, blob: &[u8]) -> Result<(Calculation, Vec<u8>), ShimError> {
    let mut r = wire::Reader::new(blob);
    r.expect_magic(wire::MAGIC_FORMULAS)?;
    let dates = crate::read_date_system(&mut r)?;
    let mut engine = crate::new_workbook(e, dates);
    let (mut sheets, mut cells) = (Vec::new(), Vec::new());
    for (name, held) in crate::read_sheets(&mut r)? {
        engine.add_sheet(&name).ok();
        sheets.push(name);
        cells.push(held);
    }
    let names = crate::read_names(&mut r, &sheets, true)?;
    let tables = read_tables(&mut r, sheets.len())?;
    let mut passed = Vec::new();
    for _ in 0..sheets.len() {
        let mut one = Passed { is_filtered: r.u8()? != 0, ..Default::default() };
        for _ in 0..r.u32()? {
            one.hidden_rows.insert(r.u32()?);
        }
        passed.push(one);
    }

    let mut reader = Reader {
        sheets: &sheets,
        tables: &tables,
        names: &names,
        refusals: Found(Vec::new(), HashMap::new()),
    };
    let (mut ready, mut formulas) = (Vec::<Ready>::new(), Vec::new());
    let mut same = HashMap::<String, usize>::new();
    let mut texts: Vec<Option<(Place, String)>> = Vec::new();
    for _ in 0..r.u32()? {
        let at = (r.u32()? as usize, r.u32()?, r.u32()?);
        let kind = r.u8()?;
        let is_place = at.0 < sheets.len()
            && (1..=MAX_ROW as u32).contains(&at.1)
            && (1..=MAX_COL as u32).contains(&at.2);
        if !is_place {
            return Err("a formula in a cell the workbook does not have".into());
        }
        let size = match kind {
            wire::FORMULA_ARRAY | wire::FORMULA_DYNAMIC => Some((r.u32()?, r.u32()?)),
            wire::FORMULA_ORDINARY | wire::FORMULA_SHARED => None,
            other => {
                let message = format!("unknown formula kind {other}");
                return Err(ShimError { code: ERR_WIRE, message });
            }
        };
        let (from, text) = if kind == wire::FORMULA_SHARED {
            let first = texts.get(r.u32()? as usize).cloned().flatten();
            first.ok_or("a shared formula without a first cell")?
        } else {
            (at, r.string()?)
        };
        match reader.formula(&text, from, at, size) {
            Ok((tree, reads, is_whole)) => {
                // The same formula says the same once it is moved to A1.
                let (down, across) = (1 - i64::from(at.1), 1 - i64::from(at.2));
                let moved = reanchor(&tree, down, across);
                let mut key = formualizer_parse::pretty::canonical_formula(&moved);
                key.push(if is_whole { '\u{1}' } else { '\u{2}' });
                key.push(if size.is_some_and(|size| size != (1, 1)) { '\u{1}' } else { '\u{2}' });
                key.push_str(&sheets[at.0]);
                let i = match same.get(&key) {
                    Some(i) => Some(*i),
                    None => reader.ready(&tree, reads, &text, at, size).map(|one| {
                        ready.push(one);
                        same.insert(key, ready.len() - 1);
                        ready.len() - 1
                    }),
                };
                if let Some(i) = i {
                    ready[i].uses += 1;
                    let ready = i;
                    let is_dynamic = kind == wire::FORMULA_DYNAMIC;
                    formulas.push(Formula { at, ready, size, is_dynamic });
                }
            }
            Err(refusals) => {
                refusals.into_iter().for_each(|why| reader.refusals.add(why, at));
            }
        }
        texts.push((kind != wire::FORMULA_SHARED).then_some((at, text)));
    }
    if !r.at_end() {
        return Err("trailing bytes after the formulas".into());
    }

    for formula in &formulas {
        for (row, col) in filled(formula) {
            cells[formula.at.0].push((row, col, LiteralValue::Empty));
            let is_total =
                |call: &String| call.starts_with("SUBTOTAL\t") || call.starts_with("AGGREGATE\t");
            if ready[formula.ready].calls.iter().any(is_total) {
                passed[formula.at.0].subtotals.insert((row, col));
            }
        }
    }
    let mut calls = Found(Vec::new(), HashMap::new());
    for one in &ready {
        for call in &one.calls {
            calls.add_several(call.clone(), one.uses, (one.sheet, one.row, one.col));
        }
    }
    let (order, of) = in_order(&sheets, &ready, &formulas, &mut reader.refusals);
    let mut open = Open::default();
    if ready.iter().any(|one| one.picks) {
        of.keys().for_each(|place| open.pending.insert(*place));
    }

    let mut w = wire::Writer::new(wire::MAGIC_FACTS);
    let place = |w: &mut wire::Writer, count: u32, at: Place| {
        [count, at.0 as u32, at.1, at.2].into_iter().for_each(|n| w.u32(n));
    };
    w.u32(formulas.iter().map(|f| filled(f).count() as u32).sum());
    w.u32(calls.0.len() as u32);
    for (call, count, at) in &calls.0 {
        w.string(call);
        place(&mut w, *count, *at);
    }
    w.u32(reader.refusals.0.len() as u32);
    for ((row, subject, detail), count, at) in &reader.refusals.0 {
        w.u32(*row);
        w.string(subject);
        w.string(detail);
        place(&mut w, *count, *at);
    }

    let formulas_count = formulas.len();
    let mut book = Book::of(cells, dates);
    book.passed = passed;
    let calculation = Calculation {
        engine,
        book,
        sheets,
        dates,
        ready,
        formulas,
        order,
        done: 0,
        has_result: vec![false; formulas_count],
        of: if open.pending.is_empty() { HashMap::new() } else { of },
        open,
        shown: Shown::default(),
        spent: Default::default(),
        written: Cell::new(0),
        last_error: e.last_error.clone(),
    };
    Ok((calculation, w.finish()))
}

fn read_tables(r: &mut wire::Reader<'_>, sheets: usize) -> Result<Vec<Table>, ShimError> {
    let mut tables = Vec::new();
    for _ in 0..r.u32()? {
        let (name, sheet) = (r.string()?, r.u32()? as usize);
        let (top, left, bottom, right) = (r.u32()?, r.u32()?, r.u32()?, r.u32()?);
        let (has_header, has_totals) = (r.u8()? != 0, r.u8()? != 0);
        let mut columns = Vec::new();
        for _ in 0..r.u32()? {
            columns.push(r.string()?);
        }
        if sheet >= sheets {
            return Err("a table on a sheet the workbook does not have".into());
        }
        tables.push(Table {
            name,
            sheet,
            top,
            left,
            bottom,
            right,
            has_header,
            has_totals,
            columns,
        });
    }
    Ok(tables)
}

/// The cells a formula gives a value to.
fn filled(formula: &Formula) -> impl Iterator<Item = (u32, u32)> {
    let ((_, row, col), (rows, columns)) = (formula.at, formula.size.unwrap_or((1, 1)));
    (0..rows).flat_map(move |i| (0..columns).map(move |j| (row + i, col + j)))
}

impl Reader<'_> {
    /// `text`, written for the cell `from`, as the tree it is in the cell `at`, with every reference and
    /// whether one pair of parentheses holds all of it.
    fn formula(
        &self,
        text: &str,
        from: Place,
        at: Place,
        size: Option<(u32, u32)>,
    ) -> Result<(ASTNode, Vec<ReferenceType>, bool), Vec<Refusal>> {
        let one = |row, subject: &str, detail: String| vec![(row, subject.to_string(), detail)];
        let tree = parse_formula(text).map_err(|why| one(wire::REFUSED_PARSER, "", why))?;
        let tree = with_unknown(&tree);
        let seen = preflight::inspect(text, &tree);
        if let Some(preflight::Refusal::Structural(why)) = seen.refusal() {
            return Err(one(wire::REFUSED_LIMIT, "", why));
        }
        let mut refusals = Vec::new();
        if has_lost_digits(text) {
            refusals.push((
                wire::REFUSED_FORM,
                String::new(),
                "a number of more than 15 digits".to_string(),
            ));
        }

        let (down, across) =
            (i64::from(at.1) - i64::from(from.1), i64::from(at.2) - i64::from(from.2));
        let tree = tables::sheet_by_sheet(&intersect::constants(&tree), self.sheets);
        let tree = reanchor(&tree, down, across);
        let place = tables::Place { sheet: at.0, row: at.1, column: at.2 };
        let with_tables = |tree: &ASTNode| {
            tables::write_out(tree, self.tables, self.sheets, place)
                .map_err(|why| one(wire::REFUSED_NAME, "", why))
        };
        let mut written = self.names.write_out(&with_tables(&tree)?, at.0, at.1, at.2);
        written.unresolved.dedup();
        for (name, why) in written.unresolved {
            refusals.push((wire::REFUSED_NAME, name, why));
        }
        let tree = with_tables(&intersect::constants(&written.tree))?;
        let tree = names::spell(&tree, self.sheets);

        let mut seen = preflight::inspect(text, &tree);
        if let Some(preflight::Refusal::Structural(why)) = seen.refusal() {
            return Err(one(wire::REFUSED_LIMIT, "", why));
        }
        if seen.flags & wire::FLAG_EXTERNAL_REFERENCE != 0 {
            let what = "a cell of another workbook".to_string();
            refusals.push((wire::REFUSED_EXTERNAL, String::new(), what));
        }
        if seen.flags & wire::FLAG_ARRAY_LITERAL != 0 {
            seen.unsupported.push("an array constant with something else in it".to_string());
        }
        for what in seen.unsupported {
            refusals.push((wire::REFUSED_FORM, String::new(), what));
        }

        let mut reads = Vec::new();
        references(&tree, true, &mut reads);
        for reference in &reads {
            let sheet = match reference {
                ReferenceType::Cell { sheet: Some(sheet), .. }
                | ReferenceType::Range { sheet: Some(sheet), .. } => sheet,
                _ => continue,
            };
            if !self.sheets.contains(sheet) {
                let why = "the workbook has no such sheet".to_string();
                refusals.push((wire::REFUSED_NAME, sheet.clone(), why));
            }
        }
        if !refusals.is_empty() {
            return Err(refusals);
        }
        let tree = plain(&tree);
        if size.is_some_and(|size| size != (1, 1)) && names_no_cell(&tree) {
            let what = "ROW() or COLUMN() in an array formula over several cells".to_string();
            return Err(one(wire::REFUSED_FORM, "", what));
        }
        let tree = match size {
            None => intersect::ordinary(&tree, at.1, at.2),
            Some(_) => tree,
        };
        if let Some(name) = one_over_several(&tree) {
            let what = format!("{name} of several cells");
            return Err(one(wire::REFUSED_FORM, "", what));
        }
        reads.clear();
        references(&tree, true, &mut reads);
        Ok((tree, reads, is_in_parentheses(text)))
    }

    /// The formula as it is calculated, or `None` when it cannot be, which is noted.
    fn ready(
        &mut self,
        tree: &ASTNode,
        reads: Vec<ReferenceType>,
        text: &str,
        at: Place,
        size: Option<(u32, u32)>,
    ) -> Option<Ready> {
        let mut calls = Vec::new();
        shape::calls(tree, &mut calls);
        calls.retain(|call| !call.starts_with(intersect::ONE_OF));
        let one_by_one = match size {
            Some(size) if size != (1, 1) => shape::whole(tree),
            _ => shape::cell_by_cell(tree),
        };
        match one_by_one {
            Ok(tree) => {
                let tree = correct(&shown(&tree), text);
                let picks = picks(&tree);
                Some(Ready {
                    tree,
                    row: at.1,
                    col: at.2,
                    reads,
                    picks,
                    calls,
                    uses: 0,
                    sheet: at.0,
                })
            }
            Err(why) => {
                self.refusals.add((wire::REFUSED_FORM, String::new(), why), at);
                None
            }
        }
    }
}

/// Whether it asks for the row or the column of the cell it stands in.
fn names_no_cell(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::Function { name, args } if args.is_empty() => {
            matches!(name.as_str(), "ROW" | "COLUMN")
        }
        _ => children(node).into_iter().any(names_no_cell),
    }
}

/// A function of one cell that is given several. Excel reads the first of them, or none, and lays none
/// of these out cell by cell as it does the others.
fn one_over_several(node: &ASTNode) -> Option<&str> {
    if let ASTNodeType::Function { name, args } = &node.node_type {
        let is_one = matches!(name.as_str(), "N" | "T" | "ISEVEN" | "ISODD");
        if is_one && args.iter().any(|arg| shape::shape(arg) != shape::Shape::One) {
            return Some(name);
        }
    }
    children(node).into_iter().find_map(one_over_several)
}

/// `node` with `#NAME?` for every function that Excel does not know as the file names it.
fn with_unknown(node: &ASTNode) -> ASTNode {
    match &node.node_type {
        ASTNodeType::Function { name, .. } if preflight::is_without_prefix(name) => {
            literal(error(ExcelErrorKind::Name))
        }
        _ => map_children(node, &mut with_unknown),
    }
}

/// `node` with every `TEXT` asked of the caller ([`crate::shown`]).
fn shown(node: &ASTNode) -> ASTNode {
    let mut node = map_children(node, &mut shown);
    match &mut node.node_type {
        ASTNodeType::Function { name, args } if name == "TEXT" && args.len() == 2 => {
            *name = SHOWN.to_string();
        }
        _ => {}
    }
    node
}

/// `node` with every function by the name the engine and the profile know it by.
fn plain(node: &ASTNode) -> ASTNode {
    let mut node = map_children(node, &mut plain);
    if let ASTNodeType::Function { name, .. } = &mut node.node_type {
        *name = preflight::plain_name(name);
    }
    node
}

/// Whether `INDEX` picks from cells directly, which [`references`] leaves out.
fn picks(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::Function { name, args } if name == "INDEX" && is_reference(args.first()) => {
            true
        }
        _ => children(node).into_iter().any(picks),
    }
}

fn is_reference(node: Option<&ASTNode>) -> bool {
    node.is_some_and(|node| matches!(node.node_type, ASTNodeType::Reference { .. }))
}

/// Every reference of `node` whose cells it reads. `ROW(A1)` looks at an address only, and `INDEX` at one
/// cell of all those it is given: which is known when it is asked, and a table may well have a formula
/// that picks out of the table it stands in.
fn references(node: &ASTNode, is_read: bool, into: &mut Vec<ReferenceType>) {
    match &node.node_type {
        ASTNodeType::Reference { reference, .. } if is_read => into.push(reference.clone()),
        ASTNodeType::Function { name, args } => {
            let is_read = !matches!(
                preflight::plain_name(name).as_str(),
                "ROW" | "COLUMN" | "ROWS" | "COLUMNS"
            );
            for (at, arg) in args.iter().enumerate() {
                let is_picked_from = at == 0 && name == "INDEX" && is_reference(Some(arg));
                references(arg, is_read && !is_picked_from, into);
            }
        }
        _ => children(node).into_iter().for_each(|child| references(child, is_read, into)),
    }
}

/// A set of cells in two orders, so that a rectangle is looked through along its short side.
#[derive(Default)]
struct Pending {
    by_row: BTreeSet<(usize, u32, u32)>,
    by_column: BTreeSet<(usize, u32, u32)>,
}

impl Pending {
    fn insert(&mut self, (sheet, row, col): Place) {
        self.by_row.insert((sheet, row, col));
        self.by_column.insert((sheet, col, row));
    }

    fn is_empty(&self) -> bool {
        self.by_row.is_empty()
    }

    fn remove(&mut self, (sheet, row, col): Place) {
        self.by_row.remove(&(sheet, row, col));
        self.by_column.remove(&(sheet, col, row));
    }

    /// The first of them in `block`.
    fn first_in(&self, sheet: usize, block: &Block) -> Option<Place> {
        let (top, left) = (block.top, block.left);
        let (bottom, right) = (top + (block.rows - 1), left + (block.columns - 1));
        if block.rows <= block.columns {
            let mut all = self.by_row.range((sheet, top, left)..=(sheet, bottom, right));
            all.find(|(_, _, col)| (left..=right).contains(col)).copied()
        } else {
            let mut all = self.by_column.range((sheet, left, top)..=(sheet, right, bottom));
            let found = all.find(|(_, _, row)| (top..=bottom).contains(row));
            found.map(|(_, col, row)| (sheet, *row, *col))
        }
    }
}

/// The cells without a result yet, and the one an evaluation came upon.
#[derive(Default)]
pub struct Open {
    pending: Pending,
    met: Cell<Option<Place>>,
}

impl Open {
    /// Looks for one in `block`. The evaluation has no answer then, and is made again later.
    pub fn look(&self, sheet: usize, block: &Block) {
        if let Some(place) = self.pending.first_in(sheet, block) {
            self.met.set(Some(place));
            unanswered("a cell that has no result yet");
        }
    }
}

/// The formulas in an order in which each comes after those it reads. A circle is refused, with the
/// cell where it closes, and the order is of no use then.
fn in_order(
    sheets: &[String],
    ready: &[Ready],
    formulas: &[Formula],
    refusals: &mut Found<Refusal>,
) -> (Vec<usize>, HashMap<Place, usize>) {
    let mut of = HashMap::with_capacity(formulas.len());
    let mut pending = Pending::default();
    for (i, formula) in formulas.iter().enumerate() {
        for (row, col) in filled(formula) {
            of.insert((formula.at.0, row, col), i);
            pending.insert((formula.at.0, row, col));
        }
    }
    let blocks = |i: usize| blocks_of(sheets, &ready[formulas[i].ready], formulas[i].at);

    let mut order = Vec::with_capacity(formulas.len());
    let mut is_open = vec![false; formulas.len()];
    // Column by column: a column that others look things up in is complete before they do.
    let mut turns: Vec<usize> = (0..formulas.len()).collect();
    turns.sort_by_key(|i| (formulas[*i].at.0, formulas[*i].at.2, formulas[*i].at.1));
    // An explicit stack: a chain of cells can be as long as the sheet.
    let mut stack: Vec<(usize, Vec<(usize, Block)>)> = Vec::new();
    for first in turns {
        if !pending.by_row.contains(&formulas[first].at) {
            continue;
        }
        is_open[first] = true;
        stack.push((first, blocks(first)));
        while let Some((i, reads)) = stack.last_mut() {
            let mut next = None;
            while let Some((sheet, block)) = reads.last() {
                next = pending.first_in(*sheet, block);
                if next.is_some() {
                    break;
                }
                // Nothing in it is left, and nothing comes back.
                reads.pop();
            }
            match next.map(|place| of[&place]) {
                Some(next) if is_open[next] => {
                    let at = formulas[next].at;
                    let why = "it reads itself, through other cells perhaps".to_string();
                    refusals.add((wire::REFUSED_CIRCULAR, String::new(), why), at);
                    return (Vec::new(), of);
                }
                Some(next) => {
                    is_open[next] = true;
                    stack.push((next, blocks(next)));
                }
                None => {
                    let i = *i;
                    for (row, col) in filled(&formulas[i]) {
                        pending.remove((formulas[i].at.0, row, col));
                    }
                    order.push(i);
                    stack.pop();
                }
            }
        }
    }
    (order, of)
}

/// The blocks a formula in the cell `at` reads, with the numbers of their sheets.
fn blocks_of(sheets: &[String], one: &Ready, at: Place) -> Vec<(usize, Block)> {
    let down = i64::from(at.1) - i64::from(one.row);
    let across = i64::from(at.2) - i64::from(one.col);
    let all = one.reads.iter().filter_map(|r| Block::of(&shift_reference(r, down, across)));
    let sheet = |block: &Block| match &block.sheet {
        Some(name) => sheets.iter().position(|s| s == name).unwrap_or(at.0),
        None => at.0,
    };
    all.map(|block| (sheet(&block), block)).collect()
}

impl Calculation {
    /// The results of the next `count` formulas, as [`wire::MAGIC_RESULTS`]. `texts` are the answers to
    /// what the last call asked for, and empty where it asked for nothing.
    pub(crate) fn calculate(&mut self, count: usize, texts: &[u8]) -> Result<Vec<u8>, ShimError> {
        if self.shown.is_waiting() || !texts.is_empty() {
            self.shown.learn(texts)?;
        }
        let end = self.order.len().min(self.done.saturating_add(count));
        let (mut places, mut values) = (Vec::new(), wire::ValueWriter::new());
        'all: while self.done < end {
            // The next one, and on top of it those it turns out to need first.
            let mut stack = vec![self.order[self.done]];
            let mut is_open = HashSet::from([self.order[self.done]]);
            while let Some(i) = stack.last().copied() {
                if self.has_result[i] {
                    stack.pop();
                    continue;
                }
                let needed = match self.first_open(i, stack.len()) {
                    Some(place) => Some(place),
                    None => match self.results(i) {
                        Err(e) if e.code == ERR_REFUSED && self.shown.is_waiting() => break 'all,
                        Err(e) => match self.open.met.take() {
                            Some(place) if e.code == ERR_REFUSED => Some(place),
                            _ => return Err(e),
                        },
                        Ok(results) => {
                            let sheet = self.formulas[i].at.0;
                            for (row, col, value) in results {
                                write_value(
                                    &mut values,
                                    value.clone(),
                                    &self.sheets[sheet],
                                    row,
                                    col,
                                )?;
                                places.push((sheet as u32, row, col));
                                self.book.fill(sheet, row, col, value);
                                self.open.pending.remove((sheet, row, col));
                            }
                            self.has_result[i] = true;
                            None
                        }
                    },
                };
                if let Some(place) = needed {
                    let next = self.of[&place];
                    if !is_open.insert(next) {
                        let cell = cell_name(&self.sheets[place.0], place.1, place.2);
                        let message = format!("a formula that reads itself ({cell})");
                        return Err(ShimError { code: ERR_REFUSED, message });
                    }
                    stack.push(next);
                }
            }
            self.done += 1;
        }
        let mut w = wire::Writer::new(wire::MAGIC_RESULTS);
        self.shown.write_to(&mut w);
        w.u32(places.len() as u32);
        for (sheet, row, col) in places {
            [sheet, row, col].into_iter().for_each(|n| w.u32(n));
        }
        w.raw(&values.finish());
        Ok(w.finish())
    }

    /// A cell without a result that formula `i` reads. There is none where it is its turn, and there may
    /// be one where another formula needs it sooner.
    fn first_open(&self, i: usize, depth: usize) -> Option<Place> {
        if depth == 1 {
            return None;
        }
        let formula = &self.formulas[i];
        let blocks = blocks_of(&self.sheets, &self.ready[formula.ready], formula.at);
        blocks.iter().find_map(|(sheet, block)| self.open.pending.first_in(*sheet, block))
    }

    /// What formula `i` gives to its cells.
    fn results(&self, i: usize) -> Result<Vec<(u32, u32, LiteralValue)>, ShimError> {
        self.open.met.set(None);
        let formula = &self.formulas[i];
        let ready = &self.ready[formula.ready];
        let (number, row, col) = formula.at;
        let on = Sheet {
            wb: &self.engine,
            sheets: &self.sheets,
            number,
            book: &self.book,
            dates: self.dates,
            shown: Some(&self.shown),
            open: ready.picks.then_some(&self.open),
            spent: self.spent.each_ref(),
        };
        let moved = (i64::from(row) - i64::from(ready.row), i64::from(col) - i64::from(ready.col));
        let at = At { row, col, moved };
        let failed = |why: Failure| {
            let cell = cell_name(&self.sheets[number], row, col);
            match why {
                Failure::Engine(why) => {
                    ShimError { code: ERR_ENGINE, message: format!("calculating {cell}: {why}") }
                }
                Failure::Unanswered(why) => {
                    ShimError { code: ERR_REFUSED, message: format!("{why} ({cell})") }
                }
            }
        };
        let (rows, columns) = match formula.size {
            None | Some((1, 1)) => {
                let value = on.value(&ready.tree, at).and_then(|value| self.result(value));
                return Ok(vec![(row, col, value.map_err(failed)?)]);
            }
            Some(size) => size,
        };
        let given = on.values(&ready.tree, at).map_err(failed)?;
        let is_as_large = given.size() == (rows as usize, columns as usize);
        if formula.is_dynamic && !is_as_large {
            return Err(failed(Failure::Unanswered(
                "an array that fills another number of cells than when it was saved",
            )));
        }
        let mut results = Vec::new();
        for (i, j) in (0..rows).flat_map(|i| (0..columns).map(move |j| (i, j))) {
            let value = given.at(i as usize, j as usize).cloned();
            let value = value.unwrap_or_else(|| error(ExcelErrorKind::Na));
            results.push((row + i, col + j, self.result(value).map_err(failed)?));
        }
        Ok(results)
    }

    /// What a cell holds of `value`: a formula that finds an empty cell is 0, and there is one zero.
    fn result(&self, value: LiteralValue) -> Result<LiteralValue, Failure> {
        match value {
            LiteralValue::Empty => Ok(LiteralValue::Number(0.0)),
            // Nor one between 0 and the smallest number with all its digits.
            LiteralValue::Number(n) if n.is_subnormal() => Ok(LiteralValue::Number(0.0)),
            LiteralValue::Number(n) => Ok(LiteralValue::Number(n + 0.0)),
            LiteralValue::Text(t) => {
                if t.len() > LONGEST_TEXT && t.encode_utf16().count() > LONGEST_TEXT {
                    return Err(Failure::Unanswered("a text of more than 32,767 characters"));
                }
                self.written.set(self.written.get() + t.len());
                if self.written.get() > MOST_TEXT {
                    return Err(Failure::Unanswered(
                        "more text than the results of one workbook may hold",
                    ));
                }
                Ok(LiteralValue::Text(t))
            }
            other => Ok(other),
        }
    }
}
