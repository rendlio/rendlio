//! Which cell of a range an ordinary formula means.
//!
//! `=A1:A9*2` in row 3 is `=A3*2`. A formula that is not entered as an array formula reads one cell of
//! a range wherever it can take one value only: the one in its own row or column, and `#VALUE!` where
//! there is none. A file does not say so. Excel shows it with an `@` when it opens one, and that is
//! how the rules here were read off it: 4,292 formulas written as an ordinary one and read back with
//! the signs in them (16.0.20625, 2026-12-30). What they say:
//!
//! * every argument of every function is of one kind ([`Kind`]), and an operator hands on what is
//!   asked of it;
//! * inside `SUMPRODUCT` and its like everything is taken whole, `LEN(A1:A9)` too. Not so in `IF`,
//!   `CHOOSE`, `IFERROR`, `INDEX` and `VLOOKUP`, which want an array formula for it;
//! * an array constant is taken whole by what stands inside a `SUM`, however deep, and gives its first
//!   value where one is wanted;
//! * `IF`, `CHOOSE` and `INDEX` can hand back a range, and one cell of that is meant then
//!   ([`ONE_OF`]). What `IFS` and `SWITCH` pick is a list from there on, and only a formula that is one
//!   value altogether means one cell of it.
//!
//! After this a tree says what an array formula would have to say for the same answer, and the rest of
//! this crate reads it as one.

use formualizer_common::{ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::cells::Block;
use crate::corrections::{call, error, literal};
use crate::preflight::plain_name;
use crate::reanchor::map_children;
use crate::shape::{is_handed_back, shape, Shape};

/// The call that stands for an `@` before a function.
pub const ONE_OF: &str = "RENDLIO.ONE_OF";

/// What a function does with a range or a list among its arguments.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Kind {
    /// It takes one value.
    One,
    /// It takes a range or a list, and one value of whatever is computed.
    Range,
    /// It is given a range and cannot use it: the functions of the old add-in.
    Refuses,
    /// It takes everything whole.
    Whole,
}

/// What is wanted where a part of a formula stands.
#[derive(Clone, Copy, PartialEq)]
enum Wanted {
    One,
    /// One value of a range, and all of a list.
    OneOrList,
    RangeOrList,
    All,
}

/// The kind of argument `at` of `name`.
pub fn kind(name: &str, at: usize) -> Kind {
    use Kind::{One, Range, Refuses, Whole};
    let in_turn = |kinds: &[Kind]| kinds[at.min(kinds.len() - 1)];
    match name {
        "AND" | "OR" | "XOR" | "SUM" | "PRODUCT" | "SUMSQ" | "COUNT" | "COUNTA" | "COUNTBLANK"
        | "AVERAGE" | "AVERAGEA" | "MAX" | "MAXA" | "MIN" | "MINA" | "MEDIAN" | "STDEV"
        | "STDEV.S" | "STDEVP" | "STDEV.P" | "STDEVA" | "VAR" | "VAR.S" | "VARP" | "VAR.P"
        | "AVEDEV" | "DEVSQ" | "GEOMEAN" | "HARMEAN" | "SKEW" | "KURT" | "GCD" | "LCM"
        | "MULTINOMIAL" | "CONCAT" | "ROW" | "COLUMN" | "ISREF" => Range,
        "SUMPRODUCT" | "ROWS" | "COLUMNS" | "MODE" | "MODE.SNGL" | "CORREL" | "PEARSON"
        | "COVAR" | "COVARIANCE.P" | "COVARIANCE.S" | "RSQ" | "SLOPE" | "INTERCEPT" | "STEYX"
        | "SUMX2MY2" | "SUMX2PY2" | "SUMXMY2" | "MMULT" | "MINVERSE" | "MDETERM" => Whole,
        "EDATE" | "EOMONTH" | "ISEVEN" | "ISODD" | "WEEKNUM" | "MROUND" | "QUOTIENT"
        | "YEARFRAC" | "SQRTPI" | "FACTDOUBLE" | "DELTA" | "N" | "T" | "EFFECT" | "NOMINAL"
        | "CUMIPMT" | "CUMPRINC" | "DOLLARDE" | "DOLLARFR" | "ERF" | "ERFC" | "CONVERT"
        | "BIN2DEC" | "BIN2HEX" | "DEC2BIN" | "DEC2HEX" | "HEX2DEC" | "OCT2DEC" => Refuses,
        "LARGE" | "SMALL" | "PERCENTILE" | "PERCENTILE.INC" | "PERCENTILE.EXC" | "QUARTILE"
        | "QUARTILE.INC" | "QUARTILE.EXC" | "PERCENTRANK" | "PERCENTRANK.INC" | "TRIMMEAN"
        | "COUNTIF" => in_turn(&[Range, One]),
        "COUNTIFS" => [Range, One][at % 2],
        "SUMIF" | "AVERAGEIF" => in_turn(&[Range, One, Range]),
        "SUMIFS" | "AVERAGEIFS" | "MAXIFS" | "MINIFS" => match at {
            0 => Range,
            _ => [One, Range][at % 2],
        },
        "RANK" | "RANK.EQ" | "RANK.AVG" | "VLOOKUP" | "HLOOKUP" => in_turn(&[One, Range, One]),
        "MATCH" => in_turn(&[One, Range, Refuses]),
        "SUBTOTAL" | "NPV" => in_turn(&[One, Range]),
        "AGGREGATE" => in_turn(&[One, One, Whole]),
        "TEXTJOIN" => in_turn(&[Range, One, Range]),
        "NETWORKDAYS" | "WORKDAY" => in_turn(&[Refuses, Refuses, Range]),
        "LOOKUP" | "FORECAST" => in_turn(&[One, Whole]),
        "INDEX" | "IRR" | "MIRR" => in_turn(&[Whole, One]),
        "XLOOKUP" => in_turn(&[One, Whole, Whole, Range, One]),
        "XMATCH" => in_turn(&[One, Whole, One]),
        _ => One,
    }
}

/// `tree`, an ordinary formula in (`row`, `col`), as an array formula with the same answer.
pub fn ordinary(tree: &ASTNode, row: u32, col: u32) -> ASTNode {
    visit(tree, Wanted::One, (row, col))
}

fn visit(node: &ASTNode, wanted: Wanted, at: (u32, u32)) -> ASTNode {
    match &node.node_type {
        ASTNodeType::Reference { reference, .. } => match wanted {
            Wanted::One | Wanted::OneOrList => one_of(node, reference, at),
            _ => node.clone(),
        },
        ASTNodeType::Literal(LiteralValue::Array(rows)) if wanted == Wanted::One => literal(
            rows.first().and_then(|row| row.first()).cloned().unwrap_or(LiteralValue::Empty),
        ),
        ASTNodeType::BinaryOp { .. } | ASTNodeType::UnaryOp { .. } => {
            let wanted = if wanted == Wanted::RangeOrList { Wanted::OneOrList } else { wanted };
            map_children(node, &mut |side| visit(side, wanted, at))
        }
        ASTNodeType::Function { name, args } => function(name, args, wanted, at),
        _ => node.clone(),
    }
}

fn function(name: &str, args: &[ASTNode], wanted: Wanted, at: (u32, u32)) -> ASTNode {
    let plain = plain_name(name);
    // Inside a function of one value a list is still a list, if it was one outside.
    let handed = if wanted == Wanted::RangeOrList { Wanted::OneOrList } else { wanted };
    let given = args.iter().enumerate().map(|(i, arg)| {
        let is_picked = is_handed_back(&plain, i, args.len());
        let wanted = match (plain.as_str(), i) {
            _ if is_picked == Some(false) => Wanted::OneOrList,
            // One value of what it picks is that value of each, and so it reads no cell that it does not
            // need: a column of a schedule may have the next one among them.
            _ if is_picked == Some(true) && wanted == Wanted::One => Wanted::One,
            // They hand a value on and no range, but where everything is wanted whole.
            ("IFERROR" | "IFNA", _) if wanted != Wanted::All => handed,
            _ if is_picked == Some(true) => Wanted::RangeOrList,
            ("INDEX", 1..) | ("VLOOKUP" | "HLOOKUP", 0 | 2..) => Wanted::One,
            ("N" | "T", _) => Wanted::RangeOrList,
            _ => match kind(&plain, i) {
                Kind::One => handed,
                Kind::Whole => Wanted::All,
                Kind::Range if wanted == Wanted::All => Wanted::All,
                Kind::Range => Wanted::RangeOrList,
                Kind::Refuses if is_a_range(arg) => Wanted::RangeOrList,
                Kind::Refuses => handed,
            },
        };
        visit(arg, wanted, at)
    });
    let node = call(name, given.collect());
    let is_one = match plain.as_str() {
        "IF" | "CHOOSE" | "INDEX" => matches!(wanted, Wanted::One | Wanted::OneOrList),
        // The range one of these picks is a list from there on: `SUM(IFS(TRUE,A1:A9)*2)` takes all of it.
        "IFS" | "SWITCH" => wanted == Wanted::One,
        "IFERROR" | "IFNA" | "ROW" | "COLUMN" => wanted != Wanted::All,
        _ => return node,
    };
    // An `INDEX` of row 0 is a whole column, and the row may be computed.
    let is_open = plain == "INDEX" && args[1..].iter().any(|line| !is_a_line(line));
    if is_one && (is_open || plain == "ROW" || plain == "COLUMN" || shape(&node) != Shape::One) {
        call(ONE_OF, vec![node])
    } else {
        node
    }
}

/// Whether `node` is a range where nothing asks for one cell of it.
fn is_a_range(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::Reference { .. } => true,
        ASTNodeType::Function { name, .. } => {
            matches!(plain_name(name).as_str(), "IF" | "CHOOSE") && shape(node) != Shape::One
        }
        _ => false,
    }
}

/// Whether a row or column number is written out and not 0.
fn is_a_line(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::Literal(LiteralValue::Number(n)) => *n >= 1.0,
        ASTNodeType::Literal(LiteralValue::Int(n)) => *n >= 1,
        _ => false,
    }
}

/// The cell of `reference` that a formula in `at` means.
fn one_of(node: &ASTNode, reference: &ReferenceType, at: (u32, u32)) -> ASTNode {
    let block = match (reference, Block::of(reference)) {
        (ReferenceType::Range { .. }, Some(block)) => block,
        _ => return node.clone(),
    };
    match place(&block, at) {
        Some((down, across)) => block.part((down, across), (1, 1)).node(),
        None => literal(error(ExcelErrorKind::Value)),
    }
}

/// How far down and across in `block` stands what a formula in `at` means.
pub fn place(block: &Block, (row, col): (u32, u32)) -> Option<(u32, u32)> {
    let along = |from: u32, count: u32, at: u32| match count {
        1 => Some(0),
        _ => at.checked_sub(from).filter(|n| *n < count),
    };
    along(block.top, block.rows, row).zip(along(block.left, block.columns, col))
}

/// `tree` with every array constant as the one value it is.
pub fn constants(tree: &ASTNode) -> ASTNode {
    let ASTNodeType::Array(rows) = &tree.node_type else {
        return map_children(tree, &mut constants);
    };
    let value = |node: &ASTNode| match &node.node_type {
        ASTNodeType::Literal(v) => Some(v.clone()),
        ASTNodeType::UnaryOp { op, expr } if op == "-" || op == "+" => match &expr.node_type {
            ASTNodeType::Literal(v) => {
                let n = v.as_serial_number()?;
                Some(LiteralValue::Number(if op == "-" { -n } else { n }))
            }
            _ => None,
        },
        _ => None,
    };
    let all: Option<Vec<Vec<_>>> = rows.iter().map(|row| row.iter().map(value).collect()).collect();
    all.map_or_else(|| tree.clone(), |rows| literal(LiteralValue::Array(rows)))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn said(text: &str) -> String {
        let tree = constants(&crate::parse_formula(text).expect("a formula"));
        let tree = ordinary(&tree, 3, 26);
        formualizer_parse::pretty::canonical_formula(&tree).replace(' ', "")
    }

    /// The formula stands in Z3, so `$A$3` is what it means of `$A$1:$A$9`.
    #[test]
    fn a_function_of_one_value_takes_the_cell_beside_it() {
        for (text, expected) in [
            ("$A$1:$A$9", "=$A$3"),
            ("$A:$A*2", "=$A$3*2"),
            ("-$A$1:$A$9", "=-$A$3"),
            ("LEN($A$1:$A$9)", "=LEN($A$3)"),
            ("SUM($A$1:$A$9)", "=SUM($A$1:$A$9)"),
            ("SUM($A$1:$A$9*1)", "=SUM($A$3*1)"),
            ("SUM(LEN($A$1:$A$9))", "=SUM(LEN($A$3))"),
            ("SUMPRODUCT($A$1:$A$9*1)", "=SUMPRODUCT($A$1:$A$9*1)"),
            ("SUMPRODUCT(LEN($A$1:$A$9))", "=SUMPRODUCT(LEN($A$1:$A$9))"),
            ("SUMPRODUCT(SUM($A$1:$A$9*1))", "=SUMPRODUCT(SUM($A$1:$A$9*1))"),
            ("SUMPRODUCT(IF($A$1:$A$9,1,2))", "=SUMPRODUCT(IF($A$3,1,2))"),
            (
                "SUMPRODUCT(VLOOKUP($A$1:$A$9,$B$1:$C$9,2,0))",
                "=SUMPRODUCT(VLOOKUP($A$3,$B$1:$C$9,2,0))",
            ),
            ("MATCH(1,$A$1:$A$9*1,0)", "=MATCH(1,$A$3*1,0)"),
            ("LOOKUP(2,1/($A$1:$A$9=1),$B$1:$B$9)", "=LOOKUP(2,1/($A$1:$A$9=1),$B$1:$B$9)"),
            ("SUMIF($A$1:$A$9,$B$1:$B$9,$C$1:$C$9)", "=SUMIF($A$1:$A$9,$B$3,$C$1:$C$9)"),
            ("SUM(IF($B$1,$A$1:$A$9,2))", "=SUM(IF($B$1,$A$1:$A$9,2))"),
            ("SUM(IFS($B$1,$A$1:$A$9,$C$1:$C$9,2))", "=SUM(IFS($B$1,$A$1:$A$9,$C$3,2))"),
            (
                "SUM(SWITCH($B$1:$B$9,1,$A$1:$A$9,$C$1:$C$9))",
                "=SUM(SWITCH($B$3,1,$A$1:$A$9,$C$1:$C$9))",
            ),
            ("SWITCH($B$1,1,$A$1:$A$9,$C$1:$C$9,2)", "=SWITCH($B$1,1,$A$3,$C$3,2)"),
            ("SUM(IFS($B$1,$A$1:$A$9)*2)", "=SUM(IFS($B$1,$A$1:$A$9)*2)"),
            ("SUM(IF($B$1,$A$1:$A$9)*2)", "=SUM(RENDLIO.ONE_OF(IF($B$1,$A$1:$A$9))*2)"),
            ("IFS($B$1,$A$1:$A$9)+1", "=IFS($B$1,$A$3)+1"),
            ("SUM(IFERROR($B$1,$A$1:$A$9))", "=SUM(IFERROR($B$1,$A$3))"),
            ("SUMPRODUCT(IFERROR($B$1:$B$9,$A$1:$A$9))", "=SUMPRODUCT(IFERROR($B$3,$A$1:$A$9))"),
            ("IF($B$1,$A$1:$A$9,2)", "=IF($B$1,$A$3,2)"),
            ("INDEX($A$1:$C$9,2,3)", "=INDEX($A$1:$C$9,2,3)"),
            ("INDEX($A$1:$C$9,$B$1,3)", "=RENDLIO.ONE_OF(INDEX($A$1:$C$9,$B$1,3))"),
            ("SUM(INDEX($A$1:$C$9,0,3))", "=SUM(INDEX($A$1:$C$9,0,3))"),
            ("EDATE($A$1:$A$9,1)", "=EDATE($A$1:$A$9,1)"),
            ("EDATE(IF($B$1,$A$1:$A$9),1)", "=EDATE(IF($B$1,$A$1:$A$9),1)"),
            ("EDATE(IF($B$1,$A$1,$A$2),1)", "=EDATE(IF($B$1,$A$1,$A$2),1)"),
            ("ROW()+1", "=RENDLIO.ONE_OF(ROW())+1"),
            ("SUMPRODUCT(ROW($A$1:$A$9))", "=SUMPRODUCT(ROW($A$1:$A$9))"),
        ] {
            assert_eq!(said(text), expected, "{text}");
        }
        assert!(said("$A$5:$A$9").contains("#VALUE!"));
        assert!(said("$A$1:$C$9").contains("#VALUE!"));
        assert_eq!(said("$A$1:$Z$1"), "=$Z$1");
    }

    #[test]
    fn a_list_is_taken_whole_inside_a_sum() {
        for (text, is_whole) in [
            ("SUM(LARGE($A$1:$A$9,{1,2,3}))", true),
            ("SUM({1,2,3}*2)", true),
            ("LARGE($A$1:$A$9,{1,2,3})", false),
            ("LEN({1,2,3})", false),
            ("SUM(VLOOKUP({1,2,3},$A$1:$B$9,2,0))", false),
            ("LOOKUP($A$1,{1,2,3})", true),
        ] {
            let tree = constants(&crate::parse_formula(text).expect("a formula"));
            let mut lists = 0;
            count(&ordinary(&tree, 3, 26), &mut lists);
            assert_eq!(lists == 1, is_whole, "{text}");
        }
        fn count(node: &ASTNode, lists: &mut usize) {
            *lists +=
                usize::from(matches!(node.node_type, ASTNodeType::Literal(LiteralValue::Array(_))));
            crate::reanchor::children(node).into_iter().for_each(|child| count(child, lists));
        }
    }
}
