//! FS-04 §5.1 re-anchoring, applied by the shim over the engine's own AST.
//!
//! Why the shim and not the engine — ADR-019 decision 4, first bullet. FS-11 §1 constraint 1 says
//! Rendlio never rewrites formula text, so this walks the parsed AST and rebuilds `ReferenceType`
//! nodes, never a string. The engine has an equivalent internal path
//! (`Interpreter::evaluate_ast_with_offset`) and it is unusable here for two measured reasons,
//! both recorded in `docs/internal/discovery/RE-1153-engine-spike.md` item 4:
//!
//!   1. it is `pub(crate)`; and
//!   2. its axis shift (`shift_axis_for_offset`) returns `#REF!` when a relative part is pushed
//!      below row 1 or column 1, where FS-04 §5.1 requires a **wrap** modulo 1,048,576 / 16,384.
//!
//! `ROW()`/`COLUMN()` are deliberately not touched: they read the interpreter's current cell, so
//! the caller supplies the evaluated cell to `Interpreter::new_with_cell` and they come out right
//! without any rewrite. Defined names are likewise placement-invariant.
//!
//! **Upstream enum versions these arms were read against.** Both catch-alls below let a variant
//! they do not name through unchanged, so a variant added upstream would keep its references
//! unshifted and say nothing. At `formualizer-parse` 3.1.2 — the version ADR-019 decision 7 pins
//! and `Cargo.lock` resolves — `ASTNodeType` has exactly eight variants (`Literal`, `Omitted`,
//! `Reference`, `UnaryOp`, `BinaryOp`, `Function`, `Call`, `Array`) and `ReferenceType` seven
//! (`Cell`, `Range`, `Cell3D`, `Range3D`, `External`, `Table`, `NamedRange`).
//! [`every_ast_variant_this_module_does_not_name_is_reference_free`] and
//! [`the_reference_variants_left_unshifted_are_the_ones_named_here`] re-check both lists against
//! the linked crate on every `cargo test`, so a bump that adds a variant reddens here rather than
//! going quiet.

use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

/// ECMA-376 sheet bounds, the moduli FS-04 §5.1 names.
pub const MAX_ROW: i64 = 1_048_576;
pub const MAX_COL: i64 = 16_384;

/// `row' = ((row - 1 + delta) mod 1_048_576) + 1`, with a non-negative modulus. `axis1` is
/// 1-based, as the parser's `ReferenceType` fields are.
fn wrap(axis1: u32, delta: i64, modulus: i64) -> u32 {
    ((i64::from(axis1) - 1 + delta).rem_euclid(modulus) + 1) as u32
}

/// Shift every relative part of every reference in `node` by (`dr`, `dc`). Absolute (`$`) parts
/// are left alone; an open axis of a whole-row/whole-column reference stays open.
pub fn reanchor(node: &ASTNode, dr: i64, dc: i64) -> ASTNode {
    if dr == 0 && dc == 0 {
        return node.clone();
    }
    let node_type = match &node.node_type {
        ASTNodeType::Reference { original, reference } => ASTNodeType::Reference {
            original: original.clone(),
            reference: shift_reference(reference, dr, dc),
        },
        ASTNodeType::UnaryOp { op, expr } => {
            ASTNodeType::UnaryOp { op: op.clone(), expr: Box::new(reanchor(expr, dr, dc)) }
        }
        ASTNodeType::BinaryOp { op, left, right } => ASTNodeType::BinaryOp {
            op: op.clone(),
            left: Box::new(reanchor(left, dr, dc)),
            right: Box::new(reanchor(right, dr, dc)),
        },
        ASTNodeType::Function { name, args } => ASTNodeType::Function {
            name: name.clone(),
            args: args.iter().map(|a| reanchor(a, dr, dc)).collect(),
        },
        ASTNodeType::Call { callee, args } => ASTNodeType::Call {
            callee: Box::new(reanchor(callee, dr, dc)),
            args: args.iter().map(|a| reanchor(a, dr, dc)).collect(),
        },
        ASTNodeType::Array(rows) => ASTNodeType::Array(
            rows.iter().map(|r| r.iter().map(|a| reanchor(a, dr, dc)).collect()).collect(),
        ),
        // `Literal` and `Omitted` are the whole remainder at `formualizer-parse` 3.1.2, and
        // neither holds a reference to move. The module header says what re-checks that.
        other => other.clone(),
    };
    ASTNode::new(node_type, node.source_token.clone())
}

fn shift_reference(r: &ReferenceType, dr: i64, dc: i64) -> ReferenceType {
    match r {
        ReferenceType::Cell { sheet, row, col, row_abs, col_abs } => ReferenceType::Cell {
            sheet: sheet.clone(),
            row: if *row_abs { *row } else { wrap(*row, dr, MAX_ROW) },
            col: if *col_abs { *col } else { wrap(*col, dc, MAX_COL) },
            row_abs: *row_abs,
            col_abs: *col_abs,
        },
        ReferenceType::Range {
            sheet,
            start_row,
            start_col,
            end_row,
            end_col,
            start_row_abs,
            start_col_abs,
            end_row_abs,
            end_col_abs,
        } => ReferenceType::Range {
            sheet: sheet.clone(),
            start_row: shift_axis(*start_row, dr, *start_row_abs, MAX_ROW),
            start_col: shift_axis(*start_col, dc, *start_col_abs, MAX_COL),
            end_row: shift_axis(*end_row, dr, *end_row_abs, MAX_ROW),
            end_col: shift_axis(*end_col, dc, *end_col_abs, MAX_COL),
            start_row_abs: *start_row_abs,
            start_col_abs: *start_col_abs,
            end_row_abs: *end_row_abs,
            end_col_abs: *end_col_abs,
        },
        // The remaining five at 3.1.2 — `Cell3D`, `Range3D`, `External`, `Table`, `NamedRange`.
        // `Cell` and `Range` are what FS-04 §5.1's shifting is defined over; the others are left
        // exactly as parsed rather than relocated on a guess. `External` and `Table` do not reach
        // an evaluation: `prepare_expression` reports them as `FLAG_EXTERNAL_REFERENCE` and
        // `FLAG_STRUCTURED_REFERENCE`, which is FS-11 §3.3 step 2's W6101 and §3.2 step 2's flag,
        // and the caller refuses the conversion before asking for a value. A `NamedRange` is
        // placement-invariant by definition, and `Cell3D`/`Range3D` carry their own sheet.
        other => other.clone(),
    }
}

/// `None` is the open axis of a whole-row (`3:3`) or whole-column (`A:A`) reference. FS-04 §5.1
/// shifts the axes a reference actually names; an open axis has none to shift.
fn shift_axis(v: Option<u32>, delta: i64, is_abs: bool, modulus: i64) -> Option<u32> {
    match v {
        None => None,
        Some(x) if is_abs => Some(x),
        Some(x) => Some(wrap(x, delta, modulus)),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn only_ref(text: &str, dr: i64, dc: i64) -> ReferenceType {
        let ast = formualizer_parse::parse(text).expect("parse");
        match reanchor(&ast, dr, dc).node_type {
            ASTNodeType::Reference { reference, .. } => reference,
            other => panic!("expected a bare reference, got {other:?}"),
        }
    }

    #[test]
    fn relative_parts_shift_and_absolute_parts_do_not() {
        match only_ref("=$B2", 3, 4) {
            ReferenceType::Cell { row, col, row_abs, col_abs, .. } => {
                assert_eq!((row, col, row_abs, col_abs), (5, 2, false, true));
            }
            other => panic!("{other:?}"),
        }
    }

    /// FS-04 §5.1's wrap, at both moduli and in the direction the engine's own offset path
    /// answers with `#REF!` — the measured reason decision 4 puts this walk in the shim.
    #[test]
    fn a_negative_delta_wraps_rather_than_erroring() {
        // ((1-1-2) mod 1048576)+1 = 1048575, ((1-1-2) mod 16384)+1 = 16383.
        match only_ref("=A1", -2, -2) {
            ReferenceType::Cell { row, col, .. } => assert_eq!((row, col), (1_048_575, 16_383)),
            other => panic!("{other:?}"),
        }
    }

    /// The other edge of the same rule: a positive delta off the last row/column wraps to the
    /// first. The WI names row 1048576 and column 16384 as the cases to pin.
    #[test]
    fn the_last_row_and_column_wrap_forward_to_the_first() {
        match only_ref("=XFD1048576", 1, 1) {
            ReferenceType::Cell { row, col, .. } => assert_eq!((row, col), (1, 1)),
            other => panic!("{other:?}"),
        }
        match only_ref("=XFD1048576", 2, 3) {
            ReferenceType::Cell { row, col, .. } => assert_eq!((row, col), (2, 3)),
            other => panic!("{other:?}"),
        }
    }

    #[test]
    fn an_open_axis_stays_open() {
        match only_ref("=A:A", 5, 1) {
            ReferenceType::Range { start_row, end_row, start_col, end_col, .. } => {
                assert_eq!((start_row, end_row), (None, None));
                assert_eq!((start_col, end_col), (Some(2), Some(2)));
            }
            other => panic!("{other:?}"),
        }
    }

    #[test]
    fn a_zero_delta_is_the_identity() {
        let ast = formualizer_parse::parse("=AND($B11<=D$10,D$10<=$C11)").expect("parse");
        assert_eq!(reanchor(&ast, 0, 0), ast);
    }

    /// The Gantt rule of RE-1153's inventory, shifted one column: the two `$`-column operands keep
    /// their column and move their row, the `D$10` operand moves its column and keeps its row.
    #[test]
    fn the_gantt_rule_shifts_exactly_the_relative_parts() {
        let ast = formualizer_parse::parse("=AND($B11<=D$10,D$10<=$C11)").expect("parse");
        let shifted = reanchor(&ast, 1, 1);
        let ASTNodeType::Function { args, .. } = &shifted.node_type else {
            panic!("expected AND(...)");
        };
        let ASTNodeType::BinaryOp { left, right, .. } = &args[0].node_type else {
            panic!("expected a comparison");
        };
        match (&left.node_type, &right.node_type) {
            (
                ASTNodeType::Reference {
                    reference: ReferenceType::Cell { row: lr, col: lc, .. },
                    ..
                },
                ASTNodeType::Reference {
                    reference: ReferenceType::Cell { row: rr, col: rc, .. },
                    ..
                },
            ) => {
                assert_eq!((*lr, *lc), (12, 2), "$B11 keeps column B and moves to row 12");
                assert_eq!((*rr, *rc), (10, 5), "D$10 keeps row 10 and moves to column E");
            }
            other => panic!("{other:?}"),
        }
    }

    /// The catch-all in [`reanchor`] is safe only while every variant it does not name is
    /// reference-free. This asserts that against the linked crate rather than against the comment,
    /// so a variant added upstream is a red test here instead of a reference silently unshifted.
    #[test]
    fn every_ast_variant_this_module_does_not_name_is_reference_free() {
        let unnamed = |node: &ASTNode| -> bool {
            !matches!(
                node.node_type,
                ASTNodeType::Reference { .. }
                    | ASTNodeType::UnaryOp { .. }
                    | ASTNodeType::BinaryOp { .. }
                    | ASTNodeType::Function { .. }
                    | ASTNodeType::Call { .. }
                    | ASTNodeType::Array(_)
            )
        };

        // A literal and an omitted argument are the two the comment names, and both must land in
        // the catch-all unchanged.
        let literal = formualizer_parse::parse("=1").expect("parse");
        assert!(unnamed(&literal), "a literal is the catch-all's remainder");
        assert_eq!(reanchor(&literal, 7, 7), literal, "and it survives a shift unchanged");

        // The exhaustiveness half: `ASTNodeType` is matched exhaustively below, so a NEW variant
        // upstream fails to compile here — which is the loudest form this check can take.
        fn assert_exhaustive(t: &ASTNodeType) -> &'static str {
            match t {
                ASTNodeType::Literal(_) => "Literal",
                ASTNodeType::Reference { .. } => "Reference",
                ASTNodeType::UnaryOp { .. } => "UnaryOp",
                ASTNodeType::BinaryOp { .. } => "BinaryOp",
                ASTNodeType::Function { .. } => "Function",
                ASTNodeType::Array(_) => "Array",
                ASTNodeType::Call { .. } => "Call",
                ASTNodeType::Omitted => "Omitted",
            }
        }
        assert_eq!(assert_exhaustive(&literal.node_type), "Literal");
    }

    /// The same guard for [`shift_reference`]'s catch-all: the five variants it leaves alone are
    /// the five named in the comment, and a sixth appearing upstream fails to compile.
    #[test]
    fn the_reference_variants_left_unshifted_are_the_ones_named_here() {
        fn assert_exhaustive(r: &ReferenceType) -> &'static str {
            match r {
                ReferenceType::Cell { .. } => "Cell",
                ReferenceType::Range { .. } => "Range",
                ReferenceType::Cell3D { .. } => "Cell3D",
                ReferenceType::Range3D { .. } => "Range3D",
                ReferenceType::External { .. } => "External",
                ReferenceType::Table(_) => "Table",
                ReferenceType::NamedRange(_) => "NamedRange",
            }
        }
        let cell = only_ref("=A1", 0, 0);
        assert_eq!(assert_exhaustive(&cell), "Cell");
    }
}
