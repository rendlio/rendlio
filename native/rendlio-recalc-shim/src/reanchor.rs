//! FS-04 §5.1 re-anchoring, applied by the shim over the engine's own AST.
//!
//! Why the shim and not the engine — ADR-019 decision 4, first bullet. FS-11 §1 constraint 1 says
//! Rendlio never rewrites formula text, so this walks the parsed AST and rebuilds `ReferenceType`
//! nodes, never a string. The engine has an equivalent internal path
//! (`Interpreter::evaluate_ast_with_offset`) and it is unusable here for two measured reasons,
//! both recorded in the unpublished discovery note RE-1153-engine-spike item 4:
//!
//!   1. it is `pub(crate)`; and
//!   2. its axis shift (`shift_axis_for_offset`) returns `#REF!` when a relative part is pushed
//!      below row 1 or column 1, where FS-04 §5.1 requires a **wrap** modulo 1,048,576 / 16,384.
//!
//! `ROW()`/`COLUMN()` are deliberately not touched: they read the interpreter's current cell, so
//! the caller supplies the evaluated cell to `Interpreter::new_with_cell` and they come out right
//! without any rewrite. A defined name is written out before this module sees the tree
//! ([`crate::names`]), so its relative references move like any other.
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

/// The direct children of a node, in source order.
pub fn children(node: &ASTNode) -> Vec<&ASTNode> {
    crate::work::add(1);
    match &node.node_type {
        ASTNodeType::UnaryOp { expr, .. } => vec![expr],
        ASTNodeType::BinaryOp { left, right, .. } => vec![left, right],
        ASTNodeType::Function { args, .. } => args.iter().collect(),
        ASTNodeType::Call { callee, args } => {
            core::iter::once(callee.as_ref()).chain(args).collect()
        }
        ASTNodeType::Array(rows) => rows.iter().flatten().collect(),
        // `Literal`, `Omitted` and `Reference` are the whole remainder at `formualizer-parse`
        // 3.1.2, and none of them has a child. The module header says what re-checks that.
        _ => Vec::new(),
    }
}

/// `node` rebuilt with `f` applied to each direct child; a node without children is copied.
pub fn map_children(node: &ASTNode, f: &mut dyn FnMut(&ASTNode) -> ASTNode) -> ASTNode {
    let node_type = match &node.node_type {
        ASTNodeType::UnaryOp { op, expr } => {
            ASTNodeType::UnaryOp { op: op.clone(), expr: Box::new(f(expr)) }
        }
        ASTNodeType::BinaryOp { op, left, right } => ASTNodeType::BinaryOp {
            op: op.clone(),
            left: Box::new(f(left)),
            right: Box::new(f(right)),
        },
        ASTNodeType::Function { name, args } => {
            ASTNodeType::Function { name: name.clone(), args: args.iter().map(f).collect() }
        }
        ASTNodeType::Call { callee, args } => {
            ASTNodeType::Call { callee: Box::new(f(callee)), args: args.iter().map(f).collect() }
        }
        ASTNodeType::Array(rows) => {
            ASTNodeType::Array(rows.iter().map(|r| r.iter().map(&mut *f).collect()).collect())
        }
        other => other.clone(),
    };
    ASTNode::new(node_type, node.source_token.clone())
}

/// Shift every relative part of every reference in `node` by (`dr`, `dc`). Absolute (`$`) parts
/// are left alone; an open axis of a whole-row/whole-column reference stays open.
///
/// A range comes out from its top-left corner to its bottom-right one, by no shift too. A range
/// that grows with the rule (`$A$5:$A1`) turns over on the way, and one whose start lies behind its
/// end is empty to the engine.
pub fn reanchor(node: &ASTNode, dr: i64, dc: i64) -> ASTNode {
    match &node.node_type {
        ASTNodeType::Reference { original, reference } => ASTNode::new(
            ASTNodeType::Reference {
                original: original.clone(),
                reference: shift_reference(reference, dr, dc),
            },
            node.source_token.clone(),
        ),
        _ => map_children(node, &mut |child| reanchor(child, dr, dc)),
    }
}

pub fn shift_reference(r: &ReferenceType, dr: i64, dc: i64) -> ReferenceType {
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
        } => {
            let ordered = |a: (Option<u32>, bool), z: (Option<u32>, bool)| match (a.0, z.0) {
                (Some(from), Some(to)) if from > to => (z, a),
                _ => (a, z),
            };
            let (top, bottom) = ordered(
                (shift_axis(*start_row, dr, *start_row_abs, MAX_ROW), *start_row_abs),
                (shift_axis(*end_row, dr, *end_row_abs, MAX_ROW), *end_row_abs),
            );
            let (left, right) = ordered(
                (shift_axis(*start_col, dc, *start_col_abs, MAX_COL), *start_col_abs),
                (shift_axis(*end_col, dc, *end_col_abs, MAX_COL), *end_col_abs),
            );
            ReferenceType::Range {
                sheet: sheet.clone(),
                start_row: top.0,
                start_col: left.0,
                end_row: bottom.0,
                end_col: right.0,
                start_row_abs: top.1,
                start_col_abs: left.1,
                end_row_abs: bottom.1,
                end_col_abs: right.1,
            }
        }
        // The remaining five at 3.1.2 — `Cell3D`, `Range3D`, `External`, `Table`, `NamedRange`.
        // `Cell` and `Range` are what FS-04 §5.1's shifting is defined over; the others are left
        // exactly as parsed rather than relocated on a guess. `External` and `Table` do not reach
        // an evaluation: the analysis form reports them as `FLAG_EXTERNAL_REFERENCE` and
        // `FLAG_STRUCTURED_REFERENCE`, which is FS-11 §3.3 step 2's W6101 and §3.2 step 2's flag,
        // and the caller refuses the conversion before asking for a value. A `NamedRange` is
        // written out before this module sees the tree, and `Cell3D`/`Range3D` are refused.
        other => other.clone(),
    }
}

/// FS-11 §4's `RelativeExtent`: "the smallest and largest offsets the expression's RELATIVE
/// references take from the prepared origin; absolute parts are excluded because they do not
/// shift. All zero when it has none."
///
/// It is computed here rather than in [`crate::preflight`] because it is defined over exactly what
/// [`reanchor`] moves: a part this module leaves alone is a part no Δ can push off the sheet, so
/// the two walks answer about the same set of nodes or the number is not the one FS-11 §2.7 (b)
/// asks for. `Cell3D`/`Range3D` therefore contribute nothing — [`shift_reference`] leaves them as
/// parsed — and neither do `External`, `Table` or `NamedRange`.
#[derive(Debug, Default, Clone, Copy, PartialEq, Eq)]
pub struct Extent {
    pub min_row: i32,
    pub max_row: i32,
    pub min_col: i32,
    pub max_col: i32,
}

/// The measurement in progress. An axis with no relative part yet is `None` rather than `(0, 0)`,
/// and that distinction is the whole of the difference between "reaches nothing" and "reaches its
/// own row": folding a zero into an axis that HAS parts would report `=SUM(A:C)`, two columns left
/// of its origin, as reaching columns −3 to **0** instead of −3 to −1 — an extent wider than the
/// expression, handed to the one check (FS-11 §2.7 (c) row 9) that decides from it whether a rule
/// can be pushed off the sheet. [`Extent`]'s four zeros are the answer for an axis that stayed
/// `None`, which is the FS's "all zero when it has none".
#[derive(Default)]
struct Measured {
    rows: Option<(i32, i32)>,
    cols: Option<(i32, i32)>,
}

impl Measured {
    fn row(&mut self, offset: i32) {
        self.rows = Some(match self.rows {
            None => (offset, offset),
            Some((lo, hi)) => (lo.min(offset), hi.max(offset)),
        });
    }

    fn col(&mut self, offset: i32) {
        self.cols = Some(match self.cols {
            None => (offset, offset),
            Some((lo, hi)) => (lo.min(offset), hi.max(offset)),
        });
    }
}

/// Measure [`Extent`] over an expression parsed at (`origin_row`, `origin_col`), both 1-based as
/// the parser's own fields are.
///
/// **Only ever called for an expression the preflight did not refuse**, which is what bounds this
/// recursion: [`crate::preflight::Inspection::refusal`] refuses anything deeper than
/// [`crate::MAX_NESTING_DEPTH`], so the tree here is at most 64 levels. That is the same guarantee
/// [`reanchor`] runs under and for the same reason — see [`crate::preflight`]'s `MAX_WALK_DEPTH`
/// for what an unbounded walk over a legal `.xlsx` costs.
pub fn relative_extent(node: &ASTNode, origin_row: u32, origin_col: u32) -> Extent {
    let mut m = Measured::default();
    measure(node, origin_row, origin_col, &mut m);
    Extent {
        min_row: m.rows.map_or(0, |(lo, _)| lo),
        max_row: m.rows.map_or(0, |(_, hi)| hi),
        min_col: m.cols.map_or(0, |(lo, _)| lo),
        max_col: m.cols.map_or(0, |(_, hi)| hi),
    }
}

fn measure(node: &ASTNode, origin_row: u32, origin_col: u32, e: &mut Measured) {
    let row_offset = |row: u32| i64::from(row) - i64::from(origin_row);
    let col_offset = |col: u32| i64::from(col) - i64::from(origin_col);
    match &node.node_type {
        ASTNodeType::Reference { reference, .. } => match reference {
            ReferenceType::Cell { row, col, row_abs, col_abs, .. } => {
                if !*row_abs {
                    e.row(row_offset(*row) as i32);
                }
                if !*col_abs {
                    e.col(col_offset(*col) as i32);
                }
            }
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
            } => {
                for (axis, is_abs) in [(start_row, start_row_abs), (end_row, end_row_abs)] {
                    if let (Some(v), false) = (axis, *is_abs) {
                        e.row(row_offset(*v) as i32);
                    }
                }
                for (axis, is_abs) in [(start_col, start_col_abs), (end_col, end_col_abs)] {
                    if let (Some(v), false) = (axis, *is_abs) {
                        e.col(col_offset(*v) as i32);
                    }
                }
            }
            // The five `shift_reference` leaves alone, for the reasons stated there.
            _ => {}
        },
        _ => {
            for child in children(node) {
                measure(child, origin_row, origin_col, e);
            }
        }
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

    #[test]
    fn a_range_runs_from_its_first_corner_to_its_last() {
        for (text, dr, rows, absolute) in [
            ("=$C$12:$B$11", 0, (11, 12), (true, true)),
            // `$A$5:$A1` anchored in row 1: from row 5 on it is A5:A5, A5:A6 …
            ("=$A$5:$A1", 0, (1, 5), (false, true)),
            ("=$A$5:$A1", 7, (5, 8), (true, false)),
        ] {
            match only_ref(text, dr, 0) {
                ReferenceType::Range { start_row, end_row, start_row_abs, end_row_abs, .. } => {
                    assert_eq!((start_row, end_row), (Some(rows.0), Some(rows.1)), "{text}");
                    assert_eq!((start_row_abs, end_row_abs), absolute, "{text}");
                }
                other => panic!("{text}: {other:?}"),
            }
        }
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

    fn extent_of(text: &str, origin: (u32, u32)) -> Extent {
        let ast = formualizer_parse::parse(text).expect("parse");
        relative_extent(&ast, origin.0, origin.1)
    }

    /// FS-11 §4's definition, on the rule this whole programme is built around: `$B11` is
    /// column-absolute so only its row counts, `D$10` is row-absolute so only its column does.
    ///
    /// Two anchors, because the interesting property is that the answer moves with the origin.
    /// At D11 — the rule's own anchor — every relative part sits exactly on it and the extent is
    /// zero; measured from F10 the same expression reaches one row down and two columns left.
    #[test]
    fn the_extent_counts_relative_parts_and_ignores_absolute_ones() {
        let rule = "=AND($B11<=D$10,D$10<=$C11)";
        assert_eq!(
            extent_of(rule, (11, 4)),
            Extent::default(),
            "at its own anchor the rule's relative rows are row 11 and its relative column is D"
        );
        assert_eq!(
            extent_of(rule, (10, 6)),
            Extent { min_row: 1, max_row: 1, min_col: -2, max_col: -2 }
        );
    }

    /// "All zero when it has none" — an expression with no reference at all, and one whose every
    /// part is absolute, answer the same way. Both are the case FS-11 §2.7 (b)'s row-9 check reads
    /// as "this rule cannot be pushed off the sheet".
    #[test]
    fn an_expression_with_no_relative_part_measures_zero() {
        assert_eq!(extent_of("=TODAY()", (11, 4)), Extent::default());
        assert_eq!(extent_of("=$D$10+$A$1", (11, 4)), Extent::default());
    }

    /// A range contributes all four of its axes, each under its own `$` flag, and an OPEN axis
    /// contributes nothing — the same three rules [`shift_reference`] applies, which is why the
    /// two walks have to name the same set of parts.
    #[test]
    fn a_range_contributes_every_axis_it_names() {
        assert_eq!(
            extent_of("=SUM(B2:E20)", (10, 4)),
            Extent { min_row: -8, max_row: 10, min_col: -2, max_col: 1 }
        );
        assert_eq!(
            extent_of("=SUM(A:C)", (10, 4)),
            Extent { min_row: 0, max_row: 0, min_col: -3, max_col: -1 },
            "an open row axis has no offset to take, and the columns still do"
        );
    }

    /// The extent is what FS-11 §2.7 (b) hands its row-9 check, so the sign matters: a reference
    /// ABOVE and LEFT of the origin is negative, and one below and right is positive.
    #[test]
    fn offsets_carry_their_sign_from_the_origin() {
        assert_eq!(
            extent_of("=A1+ZZ100", (50, 50)),
            Extent { min_row: -49, max_row: 50, min_col: -49, max_col: 652 }
        );
    }
}
