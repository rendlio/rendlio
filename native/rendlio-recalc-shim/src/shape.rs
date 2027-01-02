//! Where an expression holds several values at once, and Excel's reading of it: cell by cell.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`): a formula in
//! a conditional format is evaluated as an array formula. An operator over two ranges works pair by
//! pair, a function that takes one value and is given several answers once for each, and where the
//! whole formula comes out as several values the **top-left** one decides.
//!
//! The engine does the first for operators and not the second: `LEN($D$1:$D$3)` is its answer for
//! D1 alone, in silence. So such a call is written out — `{LEN($D$1);LEN($D$2);LEN($D$3)}` — and the
//! engine evaluates every one of them. Only the call is: what stands around it is an operator, which
//! takes the list as it takes a range, and written out with it a column of 5,000 cells would be asked
//! 5,000 times over for every cell a rule covers. An `IF` that only picks between cells is not written
//! out either ([`is_picked`]). Nothing here computes a value (ADR-002).
//!
//! Which functions Excel really asks once for each cell is not decided here: `VLOOKUP` and `INDEX`
//! take the first cell only, `EDATE` answers with an error. [`calls`] says what every call is given,
//! and FS-11 §2.7 (c) row 1 compares it with the forms `spec/recalc-profile-v1.yaml` certifies.

use formualizer_common::LiteralValue;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::functions::reads_cells;
use crate::intersect::{kind, Kind, ONE_OF};
use crate::reanchor::{children, map_children};

/// How many nodes one expression may gain by being written out: some thousand cells for a call of
/// ordinary length. The engine walks them for every cell a rule covers.
const MAX_WRITTEN_OUT: u64 = 65_536;

/// How many cells one operand of an operator may have. The engine builds every one of them for
/// every cell a rule covers, so a whole column under a `*` would be a million values per cell.
const MAX_OPERAND_CELLS: u64 = 100_000;

/// How many values a part of an expression stands for.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Shape {
    One,
    /// Rows by columns, known, and each of them can be named by itself.
    Grid(u32, u32),
    /// Several, but how many or which is known only when it is evaluated: a whole column, a range
    /// that grows with the rule (`$A$1:$A1`), what `INDEX(…,0)` or an `IF` hands back.
    Loose,
}

fn join(a: Shape, b: Shape) -> Shape {
    match (a, b) {
        (Shape::One, x) | (x, Shape::One) => x,
        (Shape::Grid(r1, c1), Shape::Grid(r2, c2))
            if (r1 == r2 || r1 == 1 || r2 == 1) && (c1 == c2 || c1 == 1 || c2 == 1) =>
        {
            Shape::Grid(r1.max(r2), c1.max(c2))
        }
        _ => Shape::Loose,
    }
}

/// Whether argument `at` of `name` takes all the values it is given together. Every other argument
/// is one value, or one call for each.
pub fn takes_all(name: &str, at: usize) -> bool {
    match name {
        // They look at an address, and at each of several.
        "ROW" | "COLUMN" | "ISREF" => false,
        ONE_OF => true,
        _ => matches!(kind(name, at), Kind::Range | Kind::Whole),
    }
}

/// Of a function that hands one of its `count` arguments back as it is, a range as a range: whether
/// argument `at` is such a one (or else helps to decide which). `None` for every other function.
pub fn is_handed_back(name: &str, at: usize, count: usize) -> Option<bool> {
    match name {
        "IF" | "CHOOSE" | "IFERROR" | "IFNA" => Some(at > 0),
        "IFS" => Some(at % 2 == 1),
        // A last one without a partner is what it is when nothing fits.
        "SWITCH" => Some(at > 0 && (at.is_multiple_of(2) || at + 1 == count)),
        _ => None,
    }
}

/// Of a function that hands one of its arguments back: whether that one comes back whole, because what
/// decides is one value each, and the shape of all of them together. `None` for every other function.
///
/// Every argument is asked for its shape once. Asked twice, a choice within a choice takes twice as long
/// with every level, and Excel allows 64.
fn choice(name: &str, args: &[ASTNode]) -> Option<(bool, Shape)> {
    is_handed_back(name, 0, args.len())?;
    let mut is_one = true;
    let mut all = Shape::One;
    for (at, arg) in args.iter().enumerate() {
        let of = shape(arg);
        is_one &= is_handed_back(name, at, args.len()) == Some(true) || of == Shape::One;
        all = join(all, of);
    }
    Some((is_one, all))
}

/// A row or column number that asks `INDEX` for the whole line.
fn is_whole_line(arg: &ASTNode) -> bool {
    match &arg.node_type {
        ASTNodeType::Omitted => true,
        ASTNodeType::Literal(LiteralValue::Number(n)) => *n == 0.0,
        ASTNodeType::Literal(LiteralValue::Int(n)) => *n == 0,
        _ => false,
    }
}

pub fn shape(node: &ASTNode) -> Shape {
    crate::work::add(1);
    match &node.node_type {
        // A part that is the same for every cell and was computed once.
        ASTNodeType::Literal(LiteralValue::Array(rows)) => {
            Shape::Grid(rows.len() as u32, rows.first().map_or(0, Vec::len) as u32)
        }
        ASTNodeType::Literal(_) | ASTNodeType::Omitted => Shape::One,
        ASTNodeType::Reference { reference, .. } => match reference {
            ReferenceType::Cell { .. } => Shape::One,
            ReferenceType::Range {
                start_row: Some(top),
                start_col: Some(left),
                end_row: Some(bottom),
                end_col: Some(right),
                start_row_abs,
                start_col_abs,
                end_row_abs,
                end_col_abs,
                ..
            } => {
                let (rows, cols) = (top.abs_diff(*bottom) + 1, left.abs_diff(*right) + 1);
                if start_row_abs != end_row_abs || start_col_abs != end_col_abs {
                    Shape::Loose
                } else if (rows, cols) == (1, 1) {
                    Shape::One
                } else {
                    Shape::Grid(rows, cols)
                }
            }
            _ => Shape::Loose,
        },
        ASTNodeType::UnaryOp { op, expr } => match op.as_str() {
            "@" => Shape::One,
            _ => shape(expr),
        },
        ASTNodeType::BinaryOp { left, right, .. } => join(shape(left), shape(right)),
        ASTNodeType::Function { name, args } => call_shape(&name.to_ascii_uppercase(), args),
        ASTNodeType::Array(_) | ASTNodeType::Call { .. } => Shape::Loose,
    }
}

/// Whether `ROW` is asked for one whole row (`ROW(5:5)`), or `COLUMN` for one whole column: one number.
fn is_line(name: &str, of: &ASTNode) -> bool {
    let ASTNodeType::Reference { reference, .. } = &of.node_type else {
        return false;
    };
    let ReferenceType::Range {
        start_row,
        start_col,
        end_row,
        end_col,
        start_row_abs,
        start_col_abs,
        end_row_abs,
        end_col_abs,
        ..
    } = reference
    else {
        return false;
    };
    let (from, to) = match name {
        "ROW" => ((start_row, start_row_abs), (end_row, end_row_abs)),
        _ => ((start_col, start_col_abs), (end_col, end_col_abs)),
    };
    from.0.is_some() && from == to
}

fn call_shape(name: &str, args: &[ASTNode]) -> Shape {
    match (name, args) {
        ("ROW" | "COLUMN", [of]) if is_line(name, of) => Shape::One,
        ("ROW", [of]) => match shape(of) {
            Shape::Grid(1, _) => Shape::One,
            Shape::Grid(rows, _) => Shape::Grid(rows, 1),
            other => other,
        },
        ("COLUMN", [of]) => match shape(of) {
            Shape::Grid(_, 1) => Shape::One,
            Shape::Grid(_, cols) => Shape::Grid(1, cols),
            other => other,
        },
        ("INDEX", [of, line]) if matches!(shape(of), Shape::Grid(r, c) if r > 1 && c > 1) => {
            join(Shape::Loose, shape(line))
        }
        ("INDEX", [_, lines @ ..]) if lines.iter().any(is_whole_line) => Shape::Loose,
        _ => match choice(name, args) {
            // One condition picks one branch, and the branch comes back whole.
            Some((true, all)) if all != Shape::One => Shape::Loose,
            Some((_, all)) => all,
            None => args
                .iter()
                .enumerate()
                .filter(|(at, _)| !takes_all(name, *at))
                .fold(Shape::One, |all, (_, arg)| join(all, shape(arg))),
        },
    }
}

/// Every call of the expression with what it is given, as FS-11 §5.2 puts it on the wire:
/// `NAME`, then one tab-separated word for each argument —
///
/// * `-` left out, `=…` a constant as it is written, `1` one computed value;
/// * `cell` a reference to one cell, or the error that is left of one where the function reads cells;
/// * `cells` a reference to several, `line` one whose size is open;
/// * `values` several computed values, `loose` several whose number is not known.
pub fn calls(node: &ASTNode, into: &mut Vec<String>) {
    if let ASTNodeType::Function { name, args } = &node.node_type {
        let mut said = crate::preflight::plain_name(name);
        let plain = said.clone();
        for (at, arg) in args.iter().enumerate() {
            let is_lost = matches!(arg.node_type, ASTNodeType::Literal(LiteralValue::Error(_)));
            said.push('\t');
            said.push_str(&if is_lost && reads_cells(&plain, at) {
                "cell".to_string()
            } else {
                given(arg)
            });
        }
        into.push(said);
    }
    for child in children(node) {
        calls(child, into);
    }
}

fn given(arg: &ASTNode) -> String {
    let constant = |value: &LiteralValue| match value {
        LiteralValue::Text(text) => Some(format!("=\"{text}\"")),
        LiteralValue::Boolean(b) => Some(if *b { "=TRUE" } else { "=FALSE" }.to_string()),
        LiteralValue::Number(n) => Some(format!("={n}")),
        LiteralValue::Int(n) => Some(format!("={n}")),
        _ => None,
    };
    let is_reference = matches!(arg.node_type, ASTNodeType::Reference { .. });
    match (&arg.node_type, shape(arg)) {
        (ASTNodeType::Omitted, _) => "-".to_string(),
        (ASTNodeType::Literal(LiteralValue::Array(_)), _) => "values".to_string(),
        (ASTNodeType::Literal(value), _) => constant(value).unwrap_or_else(|| "1".to_string()),
        (_, Shape::One) if is_reference => "cell".to_string(),
        (_, Shape::One) => "1".to_string(),
        (_, Shape::Grid(..)) if is_reference => "cells".to_string(),
        (_, Shape::Grid(..)) => "values".to_string(),
        (_, Shape::Loose) if is_reference => "line".to_string(),
        (_, Shape::Loose) => "loose".to_string(),
    }
}

/// `tree` with every call that Excel makes once for each cell written out, or why it cannot be.
pub fn cell_by_cell(tree: &ASTNode) -> Result<ASTNode, String> {
    let mut room = MAX_WRITTEN_OUT;
    // The formula's own value is one value: of several, the top-left one.
    if let ASTNodeType::Reference { reference, original } = &tree.node_type {
        return Ok(first_cell(reference).map_or_else(|| tree.clone(), |r| leaf(r, original)));
    }
    let is_operator =
        matches!(tree.node_type, ASTNodeType::BinaryOp { .. } | ASTNodeType::UnaryOp { .. });
    match shape(tree) {
        Shape::Grid(..) if is_operator || one_for_each(tree) => {
            settle(&element(tree, 0, 0), &mut room)
        }
        Shape::Loose if one_for_each(tree) => Err(NOT_ONE_BY_ONE.to_string()),
        _ => settle(tree, &mut room),
    }
}

/// The same for a formula that fills several cells, all of whose values are wanted.
pub fn whole(tree: &ASTNode) -> Result<ASTNode, String> {
    part(tree, &mut { MAX_WRITTEN_OUT })
}

const NOT_ONE_BY_ONE: &str = "reading a result of unknown size cell by cell";

/// Whether `node` stands for several values because a call in it is asked once for each.
fn one_for_each(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::UnaryOp { op, expr } => op != "@" && one_for_each(expr),
        ASTNodeType::BinaryOp { left, right, .. } => one_for_each(left) || one_for_each(right),
        ASTNodeType::Function { name, args } => {
            let name = name.to_ascii_uppercase();
            if matches!(name.as_str(), "ROW" | "COLUMN") {
                return shape(node) != Shape::One;
            }
            match choice(&name, args) {
                Some((is_one, _)) => !is_one,
                None => args
                    .iter()
                    .enumerate()
                    .any(|(at, arg)| !takes_all(&name, at) && shape(arg) != Shape::One),
            }
        }
        _ => false,
    }
}

/// The part of `node` that belongs to row `i` and column `j`, counted from zero.
fn element(node: &ASTNode, i: u32, j: u32) -> ASTNode {
    let Shape::Grid(rows, cols) = shape(node) else {
        return node.clone();
    };
    let (i, j) = (if rows == 1 { 0 } else { i }, if cols == 1 { 0 } else { j });
    match &node.node_type {
        ASTNodeType::Reference { reference, original } => {
            cell_of(reference, i, j).map_or_else(|| node.clone(), |cell| leaf(cell, original))
        }
        ASTNodeType::Literal(LiteralValue::Array(values)) => {
            let one = values.get(i as usize).and_then(|row| row.get(j as usize));
            crate::corrections::literal(one.cloned().unwrap_or(LiteralValue::Empty))
        }
        ASTNodeType::Function { name, args } => {
            let upper = name.to_ascii_uppercase();
            let args = args
                .iter()
                .enumerate()
                .map(|(at, a)| if takes_all(&upper, at) { a.clone() } else { element(a, i, j) })
                .collect();
            let one = ASTNode::new(ASTNodeType::Function { name: name.clone(), args }, None);
            // One of these hands back the cell it picks, and of several it is the value: an empty
            // cell among them is 0.
            match is_handed_back(&crate::preflight::plain_name(name), 0, 1) {
                Some(_) => crate::corrections::call("RENDLIO.FILLED", vec![one]),
                None => one,
            }
        }
        _ => map_children(node, &mut |child| element(child, i, j)),
    }
}

/// `node` with its several-valued arguments written out where they have to be.
fn settle(node: &ASTNode, room: &mut u64) -> Result<ASTNode, String> {
    let mut failed = None;
    let mut keep = |answer: Result<ASTNode, String>, was: &ASTNode| {
        answer.unwrap_or_else(|why| {
            failed.get_or_insert(why);
            was.clone()
        })
    };
    let out = match &node.node_type {
        ASTNodeType::BinaryOp { op, left, right } => {
            // Excel raises the left power first, and the tree no longer says which of the two a pair
            // of parentheses holds.
            let is_power =
                |n: &ASTNode| matches!(&n.node_type, ASTNodeType::BinaryOp { op, .. } if op == "^");
            if op == "^" && is_power(right) {
                return Err("a power of a power".to_string());
            }
            for side in [left, right] {
                if operand_cells(side) > MAX_OPERAND_CELLS {
                    return Err("an operator over a whole column or row".to_string());
                }
            }
            map_children(node, &mut |child| keep(part(child, room), child))
        }
        _ => map_children(node, &mut |child| keep(part(child, room), child)),
    };
    failed.map_or(Ok(out), Err)
}

/// A part of a call or of an operator.
fn part(node: &ASTNode, room: &mut u64) -> Result<ASTNode, String> {
    let ASTNodeType::Function { name, args } = &node.node_type else {
        return settle(node, room);
    };
    match shape(node) {
        _ if !one_for_each(node) => settle(node, room),
        Shape::Grid(..) if is_picked(name, args) => {
            let args = args.iter().map(|arg| part(arg, room)).collect::<Result<_, _>>()?;
            Ok(crate::corrections::call("RENDLIO.PICK", args))
        }
        Shape::Grid(rows, cols) => write_out(node, rows, cols, room),
        _ => Err(NOT_ONE_BY_ONE.to_string()),
    }
}

/// Whether a call is an `IF` that picks between cells and constants, which are there whatever the
/// conditions say. Another branch may have an answer only where a condition picks it.
fn is_picked(name: &str, args: &[ASTNode]) -> bool {
    fn is_plain(arg: &ASTNode) -> bool {
        match &arg.node_type {
            ASTNodeType::Literal(_) | ASTNodeType::Reference { .. } => true,
            ASTNodeType::BinaryOp { op, left, right } => {
                op.contains(['=', '<', '>']) && is_plain(left) && is_plain(right)
            }
            ASTNodeType::Function { name, args } => is_picked(name, args) && is_plain(&args[0]),
            _ => false,
        }
    }
    name.eq_ignore_ascii_case("IF") && args.len() > 1 && args[1..].iter().all(is_plain)
}

fn write_out(node: &ASTNode, rows: u32, cols: u32, room: &mut u64) -> Result<ASTNode, String> {
    *room = u64::from(rows)
        .checked_mul(u64::from(cols) * crate::names::count(node) as u64)
        .and_then(|nodes| room.checked_sub(nodes))
        .ok_or_else(|| format!("{rows} by {cols} cells, one by one"))?;
    let mut lines = Vec::new();
    for i in 0..rows {
        let mut line = Vec::new();
        for j in 0..cols {
            line.push(settle(&element(node, i, j), room)?);
        }
        lines.push(line);
    }
    Ok(ASTNode::new(ASTNodeType::Array(lines), None))
}

/// How many cells an operand asks the engine to build at once.
fn operand_cells(node: &ASTNode) -> u64 {
    match &node.node_type {
        ASTNodeType::Reference { reference: ReferenceType::Range { .. }, .. } => {
            match shape(node) {
                Shape::One => 1,
                Shape::Grid(rows, cols) => u64::from(rows) * u64::from(cols),
                // Open, or growing with the rule. The second is bounded by the sheet's own cells.
                Shape::Loose => match &node.node_type {
                    ASTNodeType::Reference {
                        reference:
                            ReferenceType::Range { start_row: Some(_), start_col: Some(_), .. },
                        ..
                    } => 1,
                    _ => u64::MAX,
                },
            }
        }
        _ => 1,
    }
}

fn leaf(reference: ReferenceType, original: &str) -> ASTNode {
    ASTNode::new(ASTNodeType::Reference { original: original.to_string(), reference }, None)
}

/// The top-left cell of a range; an open axis starts at 1.
fn first_cell(reference: &ReferenceType) -> Option<ReferenceType> {
    match reference {
        ReferenceType::Range { start_row: Some(_), start_col: Some(_), .. } => {
            cell_of(reference, 0, 0)
        }
        ReferenceType::Range {
            sheet, start_row, start_col, start_row_abs, start_col_abs, ..
        } => Some(ReferenceType::Cell {
            sheet: sheet.clone(),
            row: start_row.unwrap_or(1),
            col: start_col.unwrap_or(1),
            row_abs: start_row.is_none() || *start_row_abs,
            col_abs: start_col.is_none() || *start_col_abs,
        }),
        _ => None,
    }
}

fn cell_of(reference: &ReferenceType, i: u32, j: u32) -> Option<ReferenceType> {
    let ReferenceType::Range {
        sheet,
        start_row: Some(top),
        start_col: Some(left),
        end_row: Some(bottom),
        end_col: Some(right),
        start_row_abs,
        start_col_abs,
        ..
    } = reference
    else {
        return None;
    };
    Some(ReferenceType::Cell {
        sheet: sheet.clone(),
        row: top.min(bottom) + i,
        col: left.min(right) + j,
        row_abs: *start_row_abs,
        col_abs: *start_col_abs,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    fn tree(text: &str) -> ASTNode {
        crate::parse_formula(text).expect("parse")
    }

    fn out(text: &str) -> String {
        cell_by_cell(&tree(text)).map_or_else(
            |why| format!("refused: {why}"),
            |t| formualizer_parse::pretty::canonical_formula(&t).replace(' ', ""),
        )
    }

    fn said(text: &str) -> Vec<String> {
        let mut all = Vec::new();
        calls(&tree(text), &mut all);
        all.iter().map(|c| c.replace('\t', " ")).collect()
    }

    #[test]
    fn a_function_of_one_value_is_asked_once_for_each_cell() {
        assert_eq!(out("SUM(LEN($D$1:$D$3))"), "=SUM({LEN($D$1);LEN($D$2);LEN($D$3)})");
        assert_eq!(
            out("SUMPRODUCT(--(MONTH($A$1:$A$2)=C1),$B$1:$B$2)"),
            "=SUMPRODUCT(--({MONTH($A$1);MONTH($A$2)}=C1),$B$1:$B$2)"
        );
        assert_eq!(
            out("SUM(IF($A$1:$B$1>1,$C1+1))"),
            "=SUM({RENDLIO.FILLED(IF($A$1>1,$C1+1)),RENDLIO.FILLED(IF($B$1>1,$C1+1))})"
        );
        assert_eq!(out("SUM(ROW($A$2:$C$3))"), "=SUM({ROW($A$2);ROW($A$3)})");
        // Relative corners move with the rule, both of them; the cells between do the same.
        assert_eq!(out("OR(EXACT($A1:$B1,\"x\"))"), "=OR({EXACT($A1,\"x\"),EXACT($B1,\"x\")})");
    }

    /// A condition over a column of 5,000 cells is asked for all of them at once.
    #[test]
    fn an_if_between_cells_and_constants_is_picked_value_by_value() {
        assert_eq!(
            out("MAX(IF($A$1:$A$9=A1,$B$1:$B$9))"),
            "=MAX(RENDLIO.PICK($A$1:$A$9=A1,$B$1:$B$9))"
        );
        assert_eq!(
            out("SUM(IF(LEN($A$1:$A$2)>1,$B$1:$B$2,0))"),
            "=SUM(RENDLIO.PICK({LEN($A$1);LEN($A$2)}>1,$B$1:$B$2,0))"
        );
        assert_eq!(out("SUM(IF($A$1:$A$99999=A1,1))"), "=SUM(RENDLIO.PICK($A$1:$A$99999=A1,1))");
        assert_eq!(
            out("MAX(IF($A$1:$A$9=A1,IF($B$1:$B$9>0,$B$1:$B$9)))"),
            "=MAX(RENDLIO.PICK($A$1:$A$9=A1,RENDLIO.PICK($B$1:$B$9>0,$B$1:$B$9)))"
        );
        // `=1/A1` has no answer where the condition does not ask for it.
        assert!(out("SUM(IF($A$1:$A$2<>0,1/$A$1:$A$2))").contains("IF($A$2<>0,1/$A$2)"));
    }

    /// What the engine reads the way Excel does stays as it is written.
    #[test]
    fn an_operator_over_ranges_is_left_to_the_engine() {
        for text in [
            "SUM($A$1:$A$3*$B$1:$B$3)>0",
            "SUMPRODUCT(($A$1:$A$9=$A1)*$B$1:$B$9)",
            "MATCH(1,($A$1:$A$9=$A1)*($B$1:$B$9=$B1),0)",
            "COUNTIF($A:$A,$A1)>1",
            "SUM(INDEX($A$1:$B$3,0,1))",
            "SUM(IF(TRUE,$A$1:$A$3))",
            "COUNTIF($A$1:$A1,$A1)",
            "ROW(3:3)+COLUMN($B:$B)",
        ] {
            let same = formualizer_parse::pretty::canonical_formula(&tree(text)).replace(' ', "");
            assert_eq!(out(text), same, "{text}");
        }
    }

    #[test]
    fn of_several_values_the_top_left_one_is_the_formulas() {
        assert_eq!(out("$A$2:$B$9"), "=$A$2");
        assert_eq!(out("$A:$A"), "=$A$1");
        assert_eq!(out("LEN($D$2:$D$3)=3"), "=LEN($D$2)=3");
        assert_eq!(out("$A1:$B1"), "=$A1");
        assert_eq!(out("$A$2:$A$9+1"), "=$A$2+1");
    }

    #[test]
    fn what_cannot_be_written_out_is_refused() {
        assert!(out("SUM(LEN($D:$D))").starts_with("refused"));
        assert!(out("SUM(LEN($D$1:$D1))").starts_with("refused"));
        assert!(out("SUM(LEN(INDEX($A$1:$B$3,0,1)))").starts_with("refused"));
        assert!(out("SUM(LEN($A$1:$A$99999))").starts_with("refused"));
        assert!(out("SUM($A:$A*2)").starts_with("refused"));
        assert!(!out("SUM($A:$A)*2").starts_with("refused"));
        assert!(out("2^A1^2").starts_with("refused"));
        assert!(!out("(2*A1)^2").starts_with("refused"));
    }

    #[test]
    fn every_call_says_what_it_is_given() {
        assert_eq!(said("SUM(LEN($D$1:$D$3))>5"), ["SUM values", "LEN cells"]);
        assert_eq!(said("WEEKDAY(D$1,2)>5"), ["WEEKDAY cell =2"]);
        assert_eq!(said("TEXT(A1+1,\"ddd\")"), ["TEXT 1 =\"ddd\""]);
        assert_eq!(said("COUNTIF($A:$A,$A1&\"*\")"), ["COUNTIF line 1"]);
        assert_eq!(said("INDEX($A$1:$B$3,0,1)"), ["INDEX cells =0 =1"]);
        assert_eq!(said("SUM(INDEX($A$1:$B$3,,1))"), ["SUM loose", "INDEX cells - =1"]);
        assert_eq!(said("_xlfn.IFNA(A1,TODAY())"), ["IFNA cell 1", "TODAY"]);
    }
}
