//! Table references, written out as the cells they mean.
//!
//! `Sales[Amount]` is a range as soon as it is known where the table stands, and
//! `Sales[[#This Row],[Amount]]` a cell of the row the formula stands in. The engine is given the
//! range. Measured in Excel 16.0.20625 on 2026-12-30:
//!
//! * `Sales[]` is the rows of the table, without the header and the totals. A file that holds `Sales`
//!   by itself names something that is not there;
//! * the names of tables and columns are read in any letters;
//! * `[#This Row]` is the row the formula stands in, on another sheet too, and outside the rows of the
//!   table `#VALUE!`.

use formualizer_common::{ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{
    ASTNode, ASTNodeType, ReferenceType, SpecialItem, TableReference, TableSpecifier,
};

use crate::corrections::{error, literal};
use crate::reanchor::map_children;

/// One table of the workbook. Rows and columns are counted from 1, and both ends belong to it.
#[derive(Clone, Debug)]
pub struct Table {
    pub name: String,
    /// The number of its sheet.
    pub sheet: usize,
    pub top: u32,
    pub left: u32,
    pub bottom: u32,
    pub right: u32,
    pub has_header: bool,
    pub has_totals: bool,
    pub columns: Vec<String>,
}

/// Where a formula stands, to say which row `[#This Row]` is.
#[derive(Clone, Copy)]
pub struct Place {
    pub sheet: usize,
    pub row: u32,
    pub column: u32,
}

/// The part of a table's rows a reference names.
#[derive(Clone, Copy, PartialEq)]
enum Rows {
    All,
    Header,
    Data,
    Totals,
    This,
}

/// `tree` with every table reference written out, or the first that cannot be.
pub fn write_out(
    tree: &ASTNode,
    tables: &[Table],
    sheets: &[String],
    at: Place,
) -> Result<ASTNode, String> {
    let mut failed = None;
    let tree = walk(tree, &mut |reference, _| match cells(reference, tables, sheets, at) {
        Ok(node) => node,
        Err(why) => {
            failed.get_or_insert(why);
            None
        }
    });
    failed.map_or(Ok(tree), Err)
}

/// `node` with a reference over several sheets, `Jan:Mar!B2`, as one to each of them. They follow each
/// other as the tabs do, and only functions that add up or count what they are given take one.
pub fn sheet_by_sheet(node: &ASTNode, sheets: &[String]) -> Result<ASTNode, String> {
    let mut failed = None;
    let tree = walk(node, &mut |reference, original| {
        over_several(reference, original).unwrap_or_else(|why| {
            failed.get_or_insert(why);
            None
        })
    });
    if let Some(why) = failed {
        return Err(why);
    }
    let mut room = MOST_APART;
    let tree = spread(&tree, sheets, &mut room);
    match room {
        0 => Err(format!("a formula that reads more than {MOST_APART} ranges of several sheets")),
        _ => Ok(tree),
    }
}

/// `reference` as one over several sheets where one pair of quotation marks stands around the first and the
/// last of them, which is how Excel writes them if one needs any: `'Jan 2026:Mar 2026'!B2`. No sheet has a
/// colon in its name. With a pair for each, or with none where one is needed, Excel reads something else.
fn over_several(reference: &ReferenceType, original: &str) -> Result<Option<ASTNode>, String> {
    let node = |reference| {
        let original = original.to_string();
        Ok(Some(ASTNode::new(ASTNodeType::Reference { original, reference }, None)))
    };
    let apart = |sheet: &str| sheet.split_once(':').map(|(a, b)| (a.to_string(), b.to_string()));
    match reference.clone() {
        ReferenceType::Cell { sheet: Some(sheet), row, col, row_abs, col_abs } => {
            let Some((sheet_first, sheet_last)) = apart(&sheet) else {
                return Ok(None);
            };
            node(ReferenceType::Cell3D { sheet_first, sheet_last, row, col, row_abs, col_abs })
        }
        ReferenceType::Range {
            sheet: Some(sheet),
            start_row,
            start_col,
            end_row,
            end_col,
            start_row_abs,
            start_col_abs,
            end_row_abs,
            end_col_abs,
        } => {
            let Some((sheet_first, sheet_last)) = apart(&sheet) else {
                return Ok(None);
            };
            node(ReferenceType::Range3D {
                sheet_first,
                sheet_last,
                start_row,
                start_col,
                end_row,
                end_col,
                start_row_abs,
                start_col_abs,
                end_row_abs,
                end_col_abs,
            })
        }
        ReferenceType::Cell3D { sheet_first, sheet_last, .. }
        | ReferenceType::Range3D { sheet_first, sheet_last, .. }
            if original.contains('\'')
                || needs_quotes(&sheet_first)
                || needs_quotes(&sheet_last) =>
        {
            Err("several sheets that are not named as Excel names them".to_string())
        }
        _ => Ok(None),
    }
}

/// Whether the name of a sheet could be read as something else: a number, a cell (`Q1`, `R1C1`) or a truth.
fn needs_quotes(name: &str) -> bool {
    let upper = name.to_uppercase();
    let letters = upper.trim_end_matches(|c: char| c.is_ascii_digit());
    let is_cell = letters.len() < upper.len()
        && (1..=3).contains(&letters.len())
        && letters.bytes().all(|b| b.is_ascii_uppercase());
    let after = |text: &str, letter: char| {
        let digits = text.strip_prefix(letter).unwrap_or(text);
        digits.trim_start_matches(|c: char| c.is_ascii_digit()).to_string()
    };
    let is_line = after(&after(&upper, 'R'), 'C').is_empty();
    is_cell
        || is_line
        || upper == "TRUE"
        || upper == "FALSE"
        || !upper.starts_with(char::is_alphabetic)
}

/// How many references one formula may have once those over several sheets are apart, less one. A
/// formula of 8,192 characters has room for 600 of them, and a workbook for any number of sheets.
const MOST_APART: usize = 20_000;

fn spread(node: &ASTNode, sheets: &[String], room: &mut usize) -> ASTNode {
    let node = map_children(node, &mut |child| spread(child, sheets, room));
    let ASTNodeType::Function { name, args } = &node.node_type else {
        return node;
    };
    let is_total = matches!(
        crate::preflight::plain_name(name).as_str(),
        "SUM"
            | "AVERAGE"
            | "COUNT"
            | "COUNTA"
            | "MIN"
            | "MAX"
            | "PRODUCT"
            | "STDEV"
            | "STDEV.S"
            | "STDEVP"
            | "STDEV.P"
            | "VAR"
            | "VAR.S"
            | "VARP"
            | "VAR.P"
    );
    if !is_total {
        return node;
    }
    let args = args.iter().flat_map(|arg| apart(arg, sheets, room).unwrap_or(vec![arg.clone()]));
    crate::corrections::call(name, args.collect())
}

/// `None` where `arg` is no reference over several sheets, or one between sheets that are not there.
fn apart(arg: &ASTNode, sheets: &[String], room: &mut usize) -> Option<Vec<ASTNode>> {
    let ASTNodeType::Reference { reference, original } = &arg.node_type else {
        return None;
    };
    let (first, last) = match reference {
        ReferenceType::Cell3D { sheet_first, sheet_last, .. }
        | ReferenceType::Range3D { sheet_first, sheet_last, .. } => (sheet_first, sheet_last),
        _ => return None,
    };
    let place = |name: &str| sheets.iter().position(|sheet| is_same(sheet, name));
    let (first, last) = (place(first)?, place(last)?);
    let on = |sheet: &String| {
        let sheet = Some(sheet.clone());
        match *reference {
            ReferenceType::Cell3D { row, col, row_abs, col_abs, .. } => {
                ReferenceType::Cell { sheet, row, col, row_abs, col_abs }
            }
            ReferenceType::Range3D {
                start_row,
                start_col,
                end_row,
                end_col,
                start_row_abs,
                start_col_abs,
                end_row_abs,
                end_col_abs,
                ..
            } => ReferenceType::Range {
                sheet,
                start_row,
                start_col,
                end_row,
                end_col,
                start_row_abs,
                start_col_abs,
                end_row_abs,
                end_col_abs,
            },
            _ => reference.clone(),
        }
    };
    let node = |reference| {
        ASTNode::new(ASTNodeType::Reference { original: original.clone(), reference }, None)
    };
    let all = &sheets[first.min(last)..=first.max(last)];
    *room = room.saturating_sub(all.len());
    (*room > 0).then(|| all.iter().map(|sheet| node(on(sheet))).collect())
}

fn walk(node: &ASTNode, with: &mut dyn FnMut(&ReferenceType, &str) -> Option<ASTNode>) -> ASTNode {
    match &node.node_type {
        ASTNodeType::Reference { reference, original } => {
            with(reference, original).unwrap_or_else(|| node.clone())
        }
        _ => map_children(node, &mut |child| walk(child, with)),
    }
}

/// `None` where `reference` is not one to a table.
fn cells(
    reference: &ReferenceType,
    tables: &[Table],
    sheets: &[String],
    at: Place,
) -> Result<Option<ASTNode>, String> {
    let named = |name: &str| tables.iter().find(|t| is_same(&t.name, name));
    let (table, specifier) = match reference {
        ReferenceType::Table(TableReference { name, specifier }) => {
            // Inside its own table a file may leave the name out.
            let own = || {
                let holds = |t: &&Table| {
                    t.sheet == at.sheet
                        && (t.top..=t.bottom).contains(&at.row)
                        && (t.left..=t.right).contains(&at.column)
                };
                tables.iter().find(holds)
            };
            let table = if name.is_empty() { own() } else { named(name) };
            let table = table.ok_or_else(|| format!("a table '{name}' that is not there"))?;
            (table, specifier.as_ref())
        }
        _ => return Ok(None),
    };
    let (rows, columns) = specifier.map_or(Ok((vec![Rows::Data], None)), |s| part(s, table))?;

    let first = table.top + u32::from(table.has_header);
    let last = table.bottom.checked_sub(u32::from(table.has_totals)).unwrap_or(table.bottom);
    let mut span: Option<(u32, u32)> = None;
    for part in rows {
        let part = match part {
            Rows::All => (table.top, table.bottom),
            Rows::Data if first <= last => (first, last),
            Rows::Header if table.has_header => (table.top, table.top),
            Rows::Totals if table.has_totals => (table.bottom, table.bottom),
            Rows::This if (first..=last).contains(&at.row) => (at.row, at.row),
            Rows::This => return Ok(Some(literal(error(ExcelErrorKind::Value)))),
            _ => return Ok(Some(literal(error(ExcelErrorKind::Ref)))),
        };
        span = Some(span.map_or(part, |all| (all.0.min(part.0), all.1.max(part.1))));
    }
    let (top, bottom) = span.unwrap_or((first, last));
    let (left, right) = columns.unwrap_or((table.left, table.right));

    let sheet = Some(sheets[table.sheet].clone());
    let reference = if (top, left) == (bottom, right) {
        ReferenceType::Cell { sheet, row: top, col: left, row_abs: true, col_abs: true }
    } else {
        ReferenceType::Range {
            sheet,
            start_row: Some(top),
            start_col: Some(left),
            end_row: Some(bottom),
            end_col: Some(right),
            start_row_abs: true,
            start_col_abs: true,
            end_row_abs: true,
            end_col_abs: true,
        }
    };
    Ok(Some(ASTNode::new(ASTNodeType::Reference { original: String::new(), reference }, None)))
}

/// What stands between the brackets: which rows, and from which column to which.
type Part = (Vec<Rows>, Option<(u32, u32)>);

fn part(specifier: &TableSpecifier, table: &Table) -> Result<Part, String> {
    let column = |name: &str| {
        let is_it = |c: &&String| is_same(c, name);
        let trimmed = |c: &&String| is_same(c.trim(), name.trim());
        let found = table.columns.iter().find(is_it).or_else(|| table.columns.iter().find(trimmed));
        let place = found.and_then(|c| table.columns.iter().position(|other| other == c));
        place
            .map(|i| table.left + i as u32)
            .ok_or_else(|| format!("a column '{name}' that table '{}' does not have", table.name))
    };
    let item = |item: &SpecialItem| match item {
        SpecialItem::Headers => Rows::Header,
        SpecialItem::Data => Rows::Data,
        SpecialItem::Totals => Rows::Totals,
        SpecialItem::All => Rows::All,
        SpecialItem::ThisRow => Rows::This,
    };
    Ok(match specifier {
        TableSpecifier::Column(name) => {
            let at = column(name)?;
            (vec![Rows::Data], Some((at, at)))
        }
        TableSpecifier::ColumnRange(from, to) => {
            let (from, to) = (column(from)?, column(to)?);
            (vec![Rows::Data], Some((from.min(to), from.max(to))))
        }
        TableSpecifier::SpecialItem(special) => (vec![item(special)], None),
        // `Sales[]`.
        TableSpecifier::All => (vec![Rows::Data], None),
        TableSpecifier::Combination(parts) => {
            let (mut rows, mut columns) = (Vec::new(), None);
            for one in parts {
                match one.as_ref() {
                    TableSpecifier::SpecialItem(special) => rows.push(item(special)),
                    other => {
                        let (_, more) = part(other, table)?;
                        if more.is_none() || columns.is_some() {
                            return Err("a table reference of several parts".to_string());
                        }
                        columns = more;
                    }
                }
            }
            if rows.is_empty() {
                rows.push(Rows::Data);
            }
            (rows, columns)
        }
        _ => return Err("a table reference that names no column".to_string()),
    })
}

fn is_same(a: &str, b: &str) -> bool {
    a.eq_ignore_ascii_case(b) || a.to_lowercase() == b.to_lowercase()
}

/// Whether a tree still holds a table reference.
pub fn has_any(node: &ASTNode) -> bool {
    match &node.node_type {
        ASTNodeType::Reference { reference: ReferenceType::Table(_), .. } => true,
        ASTNodeType::Literal(LiteralValue::Array(_)) => false,
        _ => crate::reanchor::children(node).into_iter().any(has_any),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn said(text: &str, row: u32) -> Result<String, String> {
        let table = Table {
            name: "Sales".to_string(),
            sheet: 0,
            top: 3,
            left: 2,
            bottom: 9,
            right: 4,
            has_header: true,
            has_totals: true,
            columns: ["Item", "Unit [EUR]", "Amount"].map(str::to_string).to_vec(),
        };
        let tree = crate::parse_formula(text).expect("a formula");
        let at = Place { sheet: 0, row, column: 4 };
        let tree = write_out(&tree, &[table], &["Lines".to_string()], at)?;
        Ok(formualizer_parse::pretty::canonical_formula(&tree).replace(' ', ""))
    }

    #[test]
    fn a_table_reference_is_the_cells_it_means() {
        for (text, expected) in [
            ("SUM(Sales[Amount])", "=SUM(Lines!$D$4:$D$8)"),
            ("SUM(sales[AMOUNT])", "=SUM(Lines!$D$4:$D$8)"),
            ("Sales[[#This Row],[Amount]]*2", "=Lines!$D$5*2"),
            ("Sales[[#This Row],[Unit '[EUR']]]", "=Lines!$C$5"),
            ("SUM(Sales[[#This Row],[Item]:[Amount]])", "=SUM(Lines!$B$5:$D$5)"),
            ("SUM(Sales[[Item]:[Amount]])", "=SUM(Lines!$B$4:$D$8)"),
            ("Sales[[#Headers],[Amount]]", "=Lines!$D$3"),
            ("Sales[[#Totals],[Amount]]", "=Lines!$D$9"),
            ("ROWS(Sales[#All])", "=ROWS(Lines!$B$3:$D$9)"),
            ("ROWS(Sales[#Data])", "=ROWS(Lines!$B$4:$D$8)"),
            ("ROWS(Sales[])", "=ROWS(Lines!$B$4:$D$8)"),
            ("COUNTA(Sales[[#Headers],[#Data],[Item]])", "=COUNTA(Lines!$B$3:$B$8)"),
        ] {
            assert_eq!(said(text, 5).unwrap(), expected, "{text}");
        }
        assert_eq!(said("ROWS(Sales)", 5).unwrap(), "=ROWS(Sales)");
        assert_eq!(said("Sales[[#This Row],[Amount]]", 12).unwrap(), "=#VALUE!");
        assert!(said("SUM(Sales[Price])", 5).unwrap_err().contains("Price"));
        assert!(said("SUM(Costs[Price])", 5).unwrap_err().contains("Costs"));
    }
}
