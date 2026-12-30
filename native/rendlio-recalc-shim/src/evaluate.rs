//! The order in which the engine is asked: one call at a time, the innermost first.
//!
//! The engine computes every one of them (ADR-002). It is not handed the whole tree, because it
//! plans the whole subtree again at every node: a formula of 63 nested `IF`s, which FS-11 §3.2
//! allows, took longer than a minute over 2,000 cells. With its arguments already values, a call
//! costs what the call costs, and nothing here recurses deeper than the formula is nested.

use formualizer_common::{ExcelError, LiteralValue};
use formualizer_eval::interpreter::Interpreter;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};
use formualizer_workbook::Workbook;

use crate::corrections::{by_criteria, is_criterion, is_excels, take_unanswered, Used};
use crate::reanchor::{children, map_children};

/// One sheet of a loaded workbook, to evaluate expressions on.
pub struct Sheet<'a> {
    pub wb: &'a Workbook,
    pub name: &'a str,
    /// What a sheet holds, `None` being this one.
    pub used: &'a dyn Fn(Option<&str>) -> &'a Used,
}

/// Why there is no value.
pub enum Failure {
    /// The engine failed in a way that is none of Excel's errors.
    Engine(String),
    /// Excel reads the values that came up in a way nothing here reproduces.
    Unanswered(&'static str),
}

impl Sheet<'_> {
    /// The value of `tree` at one cell.
    pub fn value(&self, tree: &ASTNode, row: u32, col: u32) -> Result<LiteralValue, Failure> {
        take_unanswered();
        let value = self.ask(&by_criteria(tree, self.used), row, col);
        if let Some(why) = take_unanswered() {
            return Err(Failure::Unanswered(why));
        }
        value.map_err(|e| Failure::Engine(e.to_string()))
    }

    /// `tree` with every part that is the same for all cells of a rule computed once.
    pub fn settled(&self, tree: &ASTNode) -> ASTNode {
        let is_leaf = matches!(
            tree.node_type,
            ASTNodeType::Literal(_) | ASTNodeType::Omitted | ASTNodeType::Reference { .. }
        );
        if is_leaf {
            return tree.clone();
        }
        if !moves(tree) && !is_criterion(tree) {
            // A part without an answer stays as it is: the rule may never ask for it.
            if let Ok(value) = self.value(tree, 1, 1) {
                return literal(value);
            }
        }
        map_children(tree, &mut |child| self.settled(child))
    }

    fn ask(&self, node: &ASTNode, row: u32, col: u32) -> Result<LiteralValue, ExcelError> {
        let wb = self.wb.engine();
        let at = formualizer_eval::Coord::from_excel(row, col, true, true);
        let id = wb.sheet_id(self.name).unwrap_or_default();
        // The evaluated cell is the origin, so `ROW()` and `COLUMN()` answer for it, and nothing is
        // written into the model.
        let cell = formualizer_eval::CellRef::new(id, at);
        reduce(&Interpreter::new_with_cell(wb, self.name, cell), node)
    }
}

fn reduce(engine: &Interpreter<'_>, node: &ASTNode) -> Result<LiteralValue, ExcelError> {
    if let ASTNodeType::Literal(value) = &node.node_type {
        return Ok(value.clone());
    }
    let mut failed = None;
    // A branch that is not taken is not asked.
    let mut skipped = branch_not_taken(engine, node)?;
    let mut at = 0;
    let call = map_children(node, &mut |child| {
        at += 1;
        if skipped.take_if(|s| *s == at - 1).is_some() {
            return literal(LiteralValue::Empty);
        }
        match &child.node_type {
            // A reference stays one: `ROW`, `COUNTIF` and `SUM` read more than its value.
            ASTNodeType::Literal(_) | ASTNodeType::Omitted | ASTNodeType::Reference { .. } => {
                child.clone()
            }
            _ => literal(reduce(engine, child).unwrap_or_else(|e| {
                failed.get_or_insert(e);
                LiteralValue::Empty
            })),
        }
    });
    if let Some(e) = failed {
        return Err(e);
    }
    match engine.evaluate_ast(&call) {
        Ok(value) => Ok(value.into_literal()),
        // Some of the engine's functions report an error as a value and some as a failed call;
        // Excel knows only the first.
        Err(e) if is_excels(e.kind) => Ok(LiteralValue::Error(e)),
        Err(e) => Err(e),
    }
}

/// The argument of an `IF` that its condition rules out.
fn branch_not_taken(engine: &Interpreter<'_>, node: &ASTNode) -> Result<Option<usize>, ExcelError> {
    let ASTNodeType::Function { name, args } = &node.node_type else {
        return Ok(None);
    };
    match args.first() {
        Some(condition) if name == "IF" => Ok(match reduce(engine, condition)? {
            LiteralValue::Boolean(true) => Some(2),
            LiteralValue::Boolean(false) => Some(1),
            _ => None,
        }),
        _ => Ok(None),
    }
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

fn literal(value: LiteralValue) -> ASTNode {
    ASTNode::new(ASTNodeType::Literal(value), None)
}
