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
//!
//! And on 2027-01-02:
//!
//! * a reference that names no table, `[Amount]`, is one to the table its formula stands in, the header and
//!   the totals with it. Outside of every table it is `#REF!`, and in a defined name wherever that is read;
//! * a range can end in a table, `C$3:Sales[[#This Row],[Amount]]` as a running total has it, and begin in one.
//!   It is the block around both of its ends;
//! * `[#Headers]` and `[#Totals]` add nothing to the other parts of a reference where the table has no such
//!   row, and are `#REF!` alone;
//! * a table or a column that is not there is `#REF!`. Names are the same by the rules of a language and not
//!   sign by sign: `GROSSE` is `große`.

use std::collections::{HashMap, HashSet};

use formualizer_common::{ExcelErrorKind, LiteralValue};
use formualizer_parse::parser::{
    ASTNode, ASTNodeType, ReferenceType, SpecialItem, TableReference, TableSpecifier,
};

use crate::brackets;
use crate::cells::Block;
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

/// The tables of a workbook, and which one is meant.
pub struct Tables {
    all: Vec<(Table, Called)>,
    called: Called,
    /// The names of the sheets in small letters.
    sheets: HashSet<String>,
}

impl Tables {
    pub fn of(tables: Vec<Table>, sheets: &[String]) -> Tables {
        let called = Called::of(tables.iter().map(|table| table.name.as_str()));
        let columns = |table: &Table| Called::of(table.columns.iter().map(String::as_str));
        let all = tables.into_iter().map(|table| (columns(&table), table));
        Tables {
            all: all.map(|(columns, table)| (table, columns)).collect(),
            called,
            sheets: sheets.iter().map(|sheet| sheet.to_lowercase()).collect(),
        }
    }

    /// The one that is called `name`, or without a name the one the formula was written in.
    fn get(&self, name: &str, from: Place) -> Result<&(Table, Called), Not> {
        if !name.is_empty() {
            let missing = || format!("the table '{name}'");
            return Ok(&self.all[self.called.place(name, missing)?]);
        }
        let holds = |(t, _): &&(Table, Called)| {
            t.sheet == from.sheet
                && (t.top..=t.bottom).contains(&from.row)
                && (t.left..=t.right).contains(&from.column)
        };
        self.all.iter().find(holds).ok_or(Not::There)
    }

    /// Whether `scope`, as a formula has it before the `!`, is a sheet of the workbook or the workbook.
    fn is_ours(&self, scope: &str) -> bool {
        let name = scope.trim_matches('\'').replace("''", "'");
        scope == "[0]" || self.sheets.contains(&name.to_lowercase())
    }
}

/// Where a formula stands, to say which row `[#This Row]` is, or where it was written, to say which table is
/// its own.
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

/// Why a reference is not the cells of a table.
enum Not {
    /// The table or the column does not exist: `#REF!`.
    There,
    /// What Excel makes of it is not known here.
    Known(String),
}

/// `tree` with every range that ends in a table as the range it is. The parser takes the cell and the colon of
/// `C$3:Sales[[#This Row],[Amount]]` for the front of the table's name, and no name has a colon.
pub fn apart_from_cells(tree: &ASTNode) -> Result<ASTNode, String> {
    let mut failed = None;
    let tree = walk(tree, &mut |reference, original| {
        let ReferenceType::Table(said) = reference else {
            return None;
        };
        let (begin, name) = said.name.rsplit_once(':')?;
        // The sheet stands before the name in the formula alone.
        let sheet = original.split_once(&said.name).map_or("", |(sheet, _)| sheet);
        let left = match formualizer_parse::parse(format!("={sheet}{begin}")) {
            Ok(left) => left,
            Err(why) => {
                failed.get_or_insert(format!("{why:?}"));
                return None;
            }
        };
        let table = TableReference { name: name.to_string(), specifier: said.specifier.clone() };
        let (original, reference) = (name.to_string(), ReferenceType::Table(table));
        let right = ASTNode::new(ASTNodeType::Reference { original, reference }, None);
        let (op, left, right) = (":".to_string(), Box::new(left), Box::new(right));
        Some(ASTNode::new(ASTNodeType::BinaryOp { op, left, right }, None))
    });
    failed.map_or(Ok(tree), Err)
}

/// `tree` with every table reference written out, or the first that cannot be. The formula stands `at` one
/// cell and was written for `from`, the first of those that share it.
pub fn write_out(
    tree: &ASTNode,
    tables: &Tables,
    sheets: &[String],
    at: Place,
    from: Place,
) -> Result<ASTNode, String> {
    let mut failed = None;
    let tree = walk(tree, &mut |reference, original| {
        let ReferenceType::Table(said) = reference else {
            return None;
        };
        let table = match original.rsplit_once('!') {
            Some((scope, _)) if !tables.is_ours(scope) => {
                Err(Not::Known(format!("a table of '{scope}'")))
            }
            _ => tables.get(&said.name, from),
        };
        match table.and_then(|table| cells(said.specifier.as_ref(), table, sheets, at)) {
            Ok(node) => Some(node),
            Err(Not::There) => Some(literal(error(ExcelErrorKind::Ref))),
            Err(Not::Known(why)) => {
                failed.get_or_insert(why);
                None
            }
        }
    });
    failed.map_or_else(|| Ok(joined(&tree, sheets, at.sheet)), Err)
}

/// `node`, a formula on the sheet `own`, with every range between two references as the block around both. An
/// error at one of the ends is the answer, the first before the second, and a range between two sheets is
/// `#VALUE!`. One that begins or ends in a function stays as it is, and is refused.
fn joined(node: &ASTNode, sheets: &[String], own: usize) -> ASTNode {
    let node = map_children(node, &mut |child| joined(child, sheets, own));
    let ASTNodeType::BinaryOp { op, left, right } = &node.node_type else {
        return node;
    };
    if op != ":" {
        return node;
    }
    let is_error =
        |end: &ASTNode| matches!(end.node_type, ASTNodeType::Literal(LiteralValue::Error(_)));
    let block = |end: &ASTNode| {
        let ASTNodeType::Reference { reference, .. } = &end.node_type else {
            return None;
        };
        let block = Block::of(reference)?;
        let sheet = match &block.sheet {
            Some(name) => sheets.iter().position(|sheet| is_same(sheet, name))?,
            None => own,
        };
        Some((sheet, block))
    };
    match (block(left), block(right)) {
        _ if is_error(left) => left.as_ref().clone(),
        (Some(_), _) if is_error(right) => right.as_ref().clone(),
        (Some((a, _)), Some((b, _))) if a != b => literal(error(ExcelErrorKind::Value)),
        (Some((sheet, a)), Some((_, b))) => block_of(
            &sheets[sheet],
            (a.top.min(b.top), a.left.min(b.left)),
            (
                (a.top + a.rows).max(b.top + b.rows) - 1,
                (a.left + a.columns).max(b.left + b.columns) - 1,
            ),
        ),
        _ => node,
    }
}

/// What a defined name says, which stands in no table: a reference in it that names none is `#REF!`.
pub fn in_a_name(tree: &ASTNode) -> ASTNode {
    walk(tree, &mut |reference, _| match reference {
        ReferenceType::Table(said) if said.name.is_empty() => {
            Some(literal(error(ExcelErrorKind::Ref)))
        }
        _ => None,
    })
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

/// The cells that `specifier` names in `table`.
fn cells(
    specifier: Option<&TableSpecifier>,
    (table, called): &(Table, Called),
    sheets: &[String],
    at: Place,
) -> Result<ASTNode, Not> {
    let (rows, columns) =
        specifier.map_or(Ok((vec![Rows::Data], None)), |s| part(s, table, called))?;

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
            Rows::This => return Ok(literal(error(ExcelErrorKind::Value))),
            _ => continue,
        };
        span = Some(span.map_or(part, |all| (all.0.min(part.0), all.1.max(part.1))));
    }
    let (top, bottom) = span.ok_or(Not::There)?;
    let (left, right) = columns.unwrap_or((table.left, table.right));

    Ok(block_of(&sheets[table.sheet], (top, left), (bottom, right)))
}

/// The cells of `sheet` from the one in the corner at the top to the other.
fn block_of(sheet: &str, (top, left): (u32, u32), (bottom, right): (u32, u32)) -> ASTNode {
    let sheet = Some(sheet.to_string());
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
    ASTNode::new(ASTNodeType::Reference { original: String::new(), reference }, None)
}

/// What stands between the brackets: which rows, and from which column to which.
type Part = (Vec<Rows>, Option<(u32, u32)>);

fn part(specifier: &TableSpecifier, table: &Table, called: &Called) -> Result<Part, Not> {
    let column = |parsed: &str| {
        let name = brackets::name_in(parsed);
        let missing = || format!("the column '{name}' of the table '{}'", table.name);
        called.place(&name, missing).map(|i| table.left + i as u32)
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
                        let (_, more) = part(other, table, called)?;
                        if more.is_none() || columns.is_some() {
                            return Err(Not::Known(
                                "a table reference of several parts".to_string(),
                            ));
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
        _ => return Err(Not::Known("a table reference that names no column".to_string())),
    })
}

fn is_same(a: &str, b: &str) -> bool {
    a.eq_ignore_ascii_case(b) || a.to_lowercase() == b.to_lowercase()
}

/// Names, and the place of the one that Excel takes for another. A table has as many columns as a sheet, and a
/// formula names some hundred.
struct Called {
    /// The names as [`folded`] has them.
    places: HashMap<String, usize>,
    /// What is ASCII in them, and whether that is all of it.
    bare: HashMap<String, bool>,
}

impl Called {
    fn of<'a>(names: impl Iterator<Item = &'a str>) -> Called {
        let mut called = Called { places: HashMap::new(), bare: HashMap::new() };
        for (at, name) in names.enumerate() {
            let name = folded(name);
            let is_all = called.bare.entry(bare(&name)).or_insert(true);
            *is_all &= name.is_ascii();
            called.places.entry(name).or_insert(at);
        }
        called
    }

    /// The place of `name`. Where none is it and Excel's own tables would have to say so of one, because the two
    /// are the same but for letters and signs beyond ASCII, the answer is that `what` is not known.
    fn place(&self, name: &str, what: impl Fn() -> String) -> Result<usize, Not> {
        let folded = folded(name);
        if let Some(at) = self.places.get(&folded) {
            return Ok(*at);
        }
        let is_like_one = match self.bare.get(&bare(&folded)) {
            Some(is_all) => !is_all || !folded.is_ascii(),
            None => false,
        };
        Err(if is_like_one || has_a_number_for_a_sign(name) {
            Not::Known(what())
        } else {
            Not::There
        })
    }
}

/// `name` in small letters, and one that stands for two as the two: `ß` is `ss`, `ﬁ` is `fi`. The hyphen that
/// only shows at the end of a line is no part of a name. A letter of a script that Excel was not asked about
/// stays as it is, and so do those whose capital is another letter to it, as in Georgian.
fn folded(name: &str) -> String {
    let is_asked = |c: char| {
        matches!(c, '\0'..='\u{52F}' | '\u{1E00}'..='\u{1FFF}' | '\u{2100}'..='\u{214F}'
            | '\u{FF21}'..='\u{FF5A}')
    };
    let mut out = String::with_capacity(name.len());
    for c in name.chars() {
        match c {
            '\u{AD}' => {}
            'ς' => out.push('σ'),
            'ß' | 'ẞ' => out.push_str("ss"),
            'œ' | 'Œ' => out.push_str("oe"),
            'æ' | 'Æ' => out.push_str("ae"),
            '\u{FB00}'..='\u{FB06}' => {
                out.extend(c.to_uppercase().flat_map(char::to_lowercase));
            }
            _ if is_asked(c) => out.extend(c.to_lowercase()),
            _ => out.push(c),
        }
    }
    out
}

/// Whether a sign stands in `name` as its number, `_x000A_` for the end of a line. Excel reads some of them
/// so.
fn has_a_number_for_a_sign(name: &str) -> bool {
    name.match_indices("_x").any(|(at, _)| {
        let rest = &name.as_bytes()[at + 2..];
        rest.len() > 4 && rest[4] == b'_' && rest[..4].iter().all(u8::is_ascii_hexdigit)
    })
}

/// What is ASCII in a name. An accent that is a sign of its own takes its letter along: `é` can be written with
/// one sign and with two.
fn bare(folded: &str) -> String {
    let mut out = String::new();
    for c in folded.chars() {
        if c.is_ascii() {
            out.push(c);
        } else if !c.is_alphanumeric() {
            out.pop();
        }
    }
    out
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

    fn sales() -> Table {
        Table {
            name: "Sales".to_string(),
            sheet: 0,
            top: 3,
            left: 2,
            bottom: 9,
            right: 6,
            has_header: true,
            has_totals: true,
            columns: ["Item", "Unit [EUR]", "Amount", "Größe, netto", "Amount!"]
                .map(str::to_string)
                .to_vec(),
        }
    }

    fn said_at(text: &str, at: (u32, u32), from: (u32, u32)) -> Result<String, String> {
        said_of(sales(), text, at, from)
    }

    fn said_of(
        table: Table,
        text: &str,
        at: (u32, u32),
        from: (u32, u32),
    ) -> Result<String, String> {
        let tree = crate::parse_formula(text).expect("a formula");
        let place = |(row, column)| Place { sheet: 0, row, column };
        let sheets = ["Lines".to_string(), "Other".to_string()];
        let tables = Tables::of(vec![table], &sheets);
        let tree = write_out(&tree, &tables, &sheets, place(at), place(from))?;
        Ok(formualizer_parse::pretty::canonical_formula(&tree).replace(' ', ""))
    }

    fn said(text: &str, row: u32) -> Result<String, String> {
        said_at(text, (row, 4), (row, 4))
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
            ("ROWS(Sales[#All])", "=ROWS(Lines!$B$3:$F$9)"),
            ("ROWS(Sales[#Data])", "=ROWS(Lines!$B$4:$F$8)"),
            ("ROWS(Sales[])", "=ROWS(Lines!$B$4:$F$8)"),
            ("COUNTA(Sales[[#Headers],[#Data],[Item]])", "=COUNTA(Lines!$B$3:$B$8)"),
            (
                "SUM(Other!Sales[Amount])+[0]!Sales[[#This Row],[Amount]]",
                "=SUM(Lines!$D$4:$D$8)+Lines!$D$5",
            ),
        ] {
            assert_eq!(said(text, 5).unwrap(), expected, "{text}");
        }
        assert_eq!(said("ROWS(Sales)", 5).unwrap(), "=ROWS(Sales)");
        assert_eq!(said("Sales[[#This Row],[Amount]]", 12).unwrap(), "=#VALUE!");
        assert!(said("SUM([1]!Sales[Amount])", 5).is_err());
    }

    /// Without the name of a table it is the one around the formula, and nothing outside of it.
    #[test]
    fn a_reference_that_names_no_table_is_one_to_its_own() {
        for (text, expected) in [
            ("SUBTOTAL(109,[Amount])", "=SUBTOTAL(109,Lines!$D$4:$D$8)"),
            ("SUM([amount])", "=SUM(Lines!$D$4:$D$8)"),
            ("SUM([[Amount]])", "=SUM(Lines!$D$4:$D$8)"),
            ("SUM([[#Data],[Item]:[Amount]])", "=SUM(Lines!$B$4:$D$8)"),
            ("SUM([#Totals])", "=SUM(Lines!$B$9:$F$9)"),
            ("SUM([GRÖSSE, NETTO])", "=SUM(Lines!$E$4:$E$8)"),
            ("SUM([Amount!])", "=SUM(Lines!$F$4:$F$8)"),
        ] {
            for row in [3, 5, 9] {
                assert_eq!(said(text, row).unwrap(), expected, "{text} in row {row}");
            }
            for cell in [(2, 4), (10, 4), (5, 1), (5, 7)] {
                let outside = said_at(text, cell, cell).unwrap();
                assert!(outside.ends_with("#REF!)"), "{text} in {cell:?}: {outside}");
            }
        }
        assert_eq!(said("[[#This Row],[Amount]]", 5).unwrap(), "=Lines!$D$5");
        assert_eq!(said("[[#This Row],[Amount]]", 9).unwrap(), "=#VALUE!");
        // Cells that share a formula share the table of the first of them, which is none here.
        assert_eq!(said_at("SUM([Amount])", (5, 4), (1, 4)).unwrap(), "=SUM(#REF!)");
        assert_eq!(said_at("[[#This Row],[Amount]]", (6, 4), (5, 4)).unwrap(), "=Lines!$D$6");
    }

    /// A running total begins in a cell and ends in the table.
    #[test]
    fn a_range_to_a_table_is_the_block_around_both_ends() {
        for (text, expected) in [
            ("SUM(D$4:Sales[[#This Row],[Amount]])", "=SUM(Lines!$D$4:$D$5)"),
            ("SUM(D$4:[[#This Row],Amount])", "=SUM(Lines!$D$4:$D$5)"),
            ("SUM(lines!$F$1:Sales[Amount])", "=SUM(Lines!$D$1:$F$8)"),
            ("SUM('Lines'!B12:C10:Sales[Amount])", "=SUM(Lines!$B$4:$D$12)"),
            ("SUM(Sales[[#Headers],[Item]]:Sales[[#This Row],[Amount]])", "=SUM(Lines!$B$3:$D$5)"),
            ("SUM(Sales[Amount]:D$2)", "=SUM(Lines!$D$2:$D$8)"),
            ("SUM(A1:Sales[#Headers]:A9)", "=SUM(Lines!$A$1:$F$9)"),
            ("D$5:Sales[[#This Row],[Amount]]", "=Lines!$D$5"),
            ("SUM(Other!D4:Sales[Amount])", "=SUM(#VALUE!)"),
            ("SUM(D4:Sales[Price])", "=SUM(#REF!)"),
            ("SUM(Other!D4:Sales[Price])", "=SUM(#REF!)"),
            ("SUM(Sales[Price]:first)", "=SUM(#REF!)"),
            // The name and the function have still to say what they are, and there is no such sheet.
            ("SUM(first:Sales[Price])", "=SUM(first:#REF!)"),
            ("SUM(INDEX(D:D,4):Sales[Price])", "=SUM(INDEX(D:D,4):#REF!)"),
            ("SUM(Nowhere!D4:Sales[Amount])", "=SUM(Nowhere!D4:Lines!$D$4:$D$8)"),
        ] {
            assert_eq!(said(text, 5).unwrap(), expected, "{text}");
        }
        for text in ["SUM(:Sales[Amount])", "SUM(D4::Sales[Amount])"] {
            assert!(crate::parse_formula(text).is_err(), "{text}");
        }
        // A cell without a sheet is one of the sheet its formula stands on, and the block is one of the
        // sheet its ends stand on.
        let (sheets, there) =
            (["Lines", "Other"].map(str::to_string), Place { sheet: 1, row: 5, column: 4 });
        for (text, expected) in [
            ("D4:Sales[Amount]", "=#VALUE!"),
            ("SUM(Lines!D$2:Sales[Amount])", "=SUM(Lines!$D$2:$D$8)"),
        ] {
            let tables = Tables::of(vec![sales()], &sheets);
            let tree = crate::parse_formula(text).unwrap();
            let tree = write_out(&tree, &tables, &sheets, there, there).unwrap();
            assert_eq!(formualizer_parse::pretty::canonical_formula(&tree), expected, "{text}");
        }
    }

    /// Somebody switches the total row off, and the formulas that name it stay in the cells.
    #[test]
    fn a_row_that_the_table_does_not_have_adds_nothing() {
        for (text, has_neither, has_no_header, has_no_totals) in [
            ("SUM(Sales[[#Data],[#Totals],[Amount]])", "$D$3:$D$9", "$D$3:$D$9", "$D$4:$D$9"),
            ("SUM(Sales[[#Headers],[#Data],[Amount]])", "$D$3:$D$9", "$D$3:$D$8", "$D$3:$D$9"),
            ("SUM([[#Totals],[#Data]])", "$B$3:$F$9", "$B$3:$F$9", "$B$4:$F$9"),
            ("SUM(Sales[#All])", "$B$3:$F$9", "$B$3:$F$9", "$B$3:$F$9"),
            ("SUM(Sales[#Totals])", "#REF!", "$B$9:$F$9", "#REF!"),
            ("SUM([[#Headers],[Amount]])", "#REF!", "#REF!", "$D$3"),
        ] {
            for (has_header, has_totals, expected) in [
                (false, false, has_neither),
                (false, true, has_no_header),
                (true, false, has_no_totals),
            ] {
                let table = Table { has_header, has_totals, ..sales() };
                let expected = match expected {
                    "#REF!" => "=SUM(#REF!)".to_string(),
                    cells => format!("=SUM(Lines!{cells})"),
                };
                assert_eq!(said_of(table, text, (5, 4), (5, 4)).unwrap(), expected, "{text}");
            }
        }
    }

    #[test]
    fn a_table_or_a_column_that_is_not_there_is_an_error() {
        for text in ["SUM(Sales[Price])", "SUM(Costs[Amount])", "SUM([Price])", "SUM([@Amount])"] {
            assert_eq!(said(text, 5).unwrap(), "=SUM(#REF!)", "{text}");
        }
    }

    #[test]
    fn names_are_compared_as_excel_compares_them() {
        for (a, b, expected) in [
            ("Amount", "AMOUNT", Some(true)),
            ("Amount", "Amounts", Some(false)),
            ("große", "GROSSE", Some(true)),
            ("GROẞE", "große", Some(true)),
            ("ﬁrst", "FIRST", Some(true)),
            ("œuvre", "Oeuvre", Some(true)),
            ("ΜΕΡΟΣ", "μερος", Some(true)),
            ("co\u{AD}op", "coop", Some(true)),
            ("Цена", "ЦЕНА", Some(true)),
            ("Größe", "Gramm", Some(false)),
            ("Café 1", "Cafe 2", Some(false)),
            ("数量 1", "数量 2", Some(false)),
            // One is not the other, or the same in other signs: nobody has said it of these.
            ("Café", "Cafe\u{301}", None),
            ("Café", "Cafe", Some(false)),
            ("数量", "价格", None),
            ("ŉx", "ʼnx", Some(false)),
            ("ა", "Ა", None),
        ] {
            let is_one = |a: &str, b: &str| match Called::of([b].into_iter()).place(a, String::new)
            {
                Ok(_) => Some(true),
                Err(Not::There) => Some(false),
                Err(Not::Known(_)) => None,
            };
            assert_eq!(is_one(a, b), expected, "{a} and {b}");
            assert_eq!(is_one(b, a), expected, "{b} and {a}");
        }
        // Two signs beyond ASCII, a plain difference, and a number for a sign.
        for (text, is_known) in [
            ("[Gro\u{308}ße, netto]", false),
            ("[Größe]", true),
            ("[Amount_x0021_]", false),
            ("[a_xyz_]", true),
        ] {
            assert_eq!(said(text, 5).is_ok(), is_known, "{text}");
        }
    }
}
