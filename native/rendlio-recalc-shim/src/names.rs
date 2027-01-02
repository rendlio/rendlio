//! Defined names, written out where a formula reads them.
//!
//! A name is a formula of its own, and Excel reads it from the cell that uses it: a relative
//! reference in it was written for A1 and moves with the reading cell, `ROW()` is that cell's row.
//! So a name is not evaluated once and kept; its tree takes the place of its name in the tree of
//! the rule. After that the engine sees one ordinary expression, the function list covers what the
//! names call, and re-anchoring moves the names' references together with the rule's own.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`):
//!
//! * the base of a relative reference is **A1**, on every sheet, with FS-04 §5.1's wrap: a name
//!   `P!$A1048576` read from row 5 is row 4;
//! * a name in a **rule** is the rule's sheet's own where that sheet declares one, else the
//!   workbook's; a name in a **name** is the workbook's, whatever sheet reads it. Where the
//!   workbook has none and only a sheet does, two shapes of the same file disagreed, so it is
//!   not resolved;
//! * Excel does not open a file whose name holds a reference without a sheet.

use std::cell::OnceCell;
use std::collections::{HashMap, HashSet};

use formualizer_common::ExcelErrorKind;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::corrections::{error, literal};
use crate::{preflight, reanchor, tables, wire, MAX_FORMULA_CHARS};

/// The most nodes one expression may have once its names are written out. Names that read names
/// can double with every step, so a small file could otherwise ask for an unbounded tree. One
/// formula as long as FS-11 §3.2 allows has no more nodes than characters; the names of a rule get
/// the same.
const MAX_NODES: usize = MAX_FORMULA_CHARS;

/// The most characters one expression may have read of names that turn out to be unusable. It is refused by
/// the first of them; the others are read to say what is wrong with each.
const MAX_UNUSABLE_CHARS: usize = 4 * MAX_FORMULA_CHARS;

/// How deep names may read names. Every level is a level of recursion here.
const MAX_NAMES_IN_NAMES: usize = 16;

/// A name's scope — the sheet that declares it, or the workbook — and its folded identifier.
type Key = (Option<usize>, String);

/// What a name says. It is read when the first formula asks for it: a workbook can declare any number of
/// names, and the caller looks at the clock and the memory between two formulas, not between two names.
struct Said {
    text: String,
    tree: OnceCell<Result<ASTNode, String>>,
}

/// What is left to one expression of [`MAX_NODES`] and [`MAX_UNUSABLE_CHARS`].
struct Room {
    nodes: usize,
    unusable: usize,
}

/// The names a workbook declares.
#[derive(Default)]
pub struct Names {
    all: HashMap<Key, Said>,
    /// The folded identifiers in `all`, whatever their scope.
    known: HashSet<String>,
    /// Whether they are read for formulas in cells, which may hold tables and array constants, and not
    /// for rules, which may not.
    pub is_for_cells: bool,
    /// The sheets, where a formula may ask for the name of one: `Plan!Rate`.
    pub sheets: Vec<String>,
}

/// An expression with every name it reads written out.
pub struct Written {
    pub tree: ASTNode,
    /// The names of the expression that could not be, with the reason. In source order.
    pub unresolved: Vec<(String, String)>,
}

impl Names {
    /// Keep what `name` says. A name that cannot be used is kept as its reason, so that it still
    /// hides the workbook's name of the same spelling. The first of two equal declarations stands.
    pub fn declare(&mut self, name: &str, sheet: Option<usize>, text: &str) {
        let said = || Said { text: text.to_string(), tree: OnceCell::new() };
        let folded = name.to_lowercase();
        self.known.insert(folded.clone());
        self.all.entry((sheet, folded)).or_insert_with(said);
    }

    /// `tree`, a rule's formula on `sheet` anchored at (`row`, `col`), with its names written out.
    pub fn write_out(&self, tree: &ASTNode, sheet: usize, row: u32, col: u32) -> Written {
        let mut unresolved = Vec::new();
        let mut room = Room { nodes: MAX_NODES, unusable: MAX_UNUSABLE_CHARS };
        let tree = replace(tree, &mut |name| {
            let (sheet, name) = self.asked_of(sheet, name);
            let own = (sheet, name.to_lowercase());
            let key = if self.all.contains_key(&own) { own } else { (None, own.1) };
            match self.body(&key, &mut Vec::new(), &mut room, 0) {
                Ok(body) => Some(reanchor::reanchor(&body, i64::from(row) - 1, i64::from(col) - 1)),
                Err(why) => {
                    unresolved.push((name.to_string(), why));
                    None
                }
            }
        });
        Written { tree, unresolved }
    }

    /// The sheet whose name is meant, and the name. `[0]` is the workbook itself.
    fn asked_of<'a>(&self, own: usize, name: &'a str) -> (Option<usize>, &'a str) {
        let Some((sheet, plain)) = name.rsplit_once('!').filter(|_| self.is_for_cells) else {
            return (Some(own), name);
        };
        let sheet = sheet.trim_matches('\'').replace("''", "'").to_lowercase();
        match self.sheets.iter().position(|s| s.to_lowercase() == sheet) {
            Some(sheet) => (Some(sheet), plain),
            None if sheet == "[0]" => (None, plain),
            None => (Some(own), name),
        }
    }

    /// What one name says, as if it were read from A1.
    ///
    /// `depth` is how many levels stand above it, of the names it was read through. Every one is a level
    /// of recursion here ([`preflight::MAX_LEVELS`]).
    fn body(
        &self,
        key: &Key,
        open: &mut Vec<Key>,
        room: &mut Room,
        depth: usize,
    ) -> Result<ASTNode, String> {
        let too_large = || Err(format!("written out it has more than {MAX_NODES} parts"));
        let said = match self.all.get(key) {
            Some(_) if room.nodes == 0 => return too_large(),
            Some(said) => self.tree_of(said, room)?,
            // One that no sheet has either is `#NAME?` in a cell.
            None if self.is_for_cells && !key.1.contains('!') && !self.known.contains(&key.1) => {
                return Ok(literal(error(ExcelErrorKind::Name)))
            }
            None => return Err("the workbook defines no such name".to_string()),
        };
        if open.contains(key) {
            return Err("it reads itself".to_string());
        }
        if open.len() >= MAX_NAMES_IN_NAMES {
            return Err(format!("it reads names more than {MAX_NAMES_IN_NAMES} deep"));
        }
        // Where a name finds no room no other is read: the expression can ask for thousands of long ones.
        match room.nodes.checked_sub(count(said)) {
            Some(left) => room.nodes = left,
            None => {
                room.nodes = 0;
                return too_large();
            }
        }
        let depth = depth + levels(said);
        if depth > preflight::MAX_LEVELS {
            return Err("written out it has too many operators one after the other".to_string());
        }
        open.push(key.clone());
        let mut failed = None;
        let tree = replace(said, &mut |name| match self.body(
            &(None, name.to_lowercase()),
            open,
            room,
            depth,
        ) {
            Ok(tree) => Some(tree),
            Err(why) => {
                failed.get_or_insert(format!("it reads '{name}': {why}"));
                None
            }
        });
        open.pop();
        failed.map_or(Ok(tree), Err)
    }

    /// The tree of one name, read now if no expression has asked for it yet.
    fn tree_of<'a>(&self, said: &'a Said, room: &mut Room) -> Result<&'a ASTNode, String> {
        let is_new = said.tree.get().is_none();
        if is_new && room.unusable == 0 {
            return Err("it was not read, after others that cannot be used".to_string());
        }
        let tree = said.tree.get_or_init(|| read(&said.text, self.is_for_cells));
        if is_new && tree.is_err() {
            room.unusable = room.unusable.saturating_sub(said.text.len());
        }
        tree.as_ref().map_err(String::clone)
    }
}

/// One name's text as a tree, or why it cannot be used. `=` is optional: a `definedName` element
/// carries none.
fn read(text: &str, is_for_cells: bool) -> Result<ASTNode, String> {
    if let Some(why) = preflight::measured(text).unreadable() {
        return Err(why);
    }
    let ast = crate::parse_formula(text).map_err(|e| format!("the parser rejects it: {e}"))?;
    let most = if is_for_cells { preflight::MAX_LEVELS } else { preflight::MAX_NESTING_DEPTH };
    let mut seen = preflight::inspect_to(text, &ast, most);
    if is_for_cells {
        seen.flags &= !(wire::FLAG_ARRAY_LITERAL | wire::FLAG_STRUCTURED_REFERENCE);
    }
    match seen.unreadable() {
        Some(why) => Err(why),
        None if seen.sheetless => Err("it holds a reference without a sheet".to_string()),
        None => Ok(tables::in_a_name(&ast)),
    }
}

/// How many nodes a tree has.
pub fn count(node: &ASTNode) -> usize {
    1 + reanchor::children(node).into_iter().map(count).sum::<usize>()
}

/// How many levels a tree has below its first.
fn levels(node: &ASTNode) -> usize {
    reanchor::children(node).into_iter().map(|child| 1 + levels(child)).max().unwrap_or(0)
}

/// `node` with every sheet named as the workbook names it: `rules!A1` is `Rules!A1`.
pub fn spell(node: &ASTNode, sheets: &[String]) -> ASTNode {
    let mut node = reanchor::map_children(node, &mut |child| spell(child, sheets));
    if let ASTNodeType::Reference {
        reference:
            ReferenceType::Cell { sheet: Some(said), .. }
            | ReferenceType::Range { sheet: Some(said), .. },
        ..
    } = &mut node.node_type
    {
        let is_said = |s: &&String| s.to_lowercase() == said.to_lowercase();
        if let Some(name) = sheets.iter().find(is_said) {
            said.clone_from(name);
        }
    }
    node
}

/// `node` with every name `with` answers for replaced by the answer.
fn replace(node: &ASTNode, with: &mut dyn FnMut(&str) -> Option<ASTNode>) -> ASTNode {
    if let ASTNodeType::Reference { reference: ReferenceType::NamedRange(name), .. } =
        &node.node_type
    {
        return with(name).unwrap_or_else(|| node.clone());
    }
    reanchor::map_children(node, &mut |child| replace(child, with))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn names(declared: &[(&str, Option<usize>, &str)]) -> Names {
        let mut n = Names::default();
        for (name, sheet, text) in declared {
            n.declare(name, *sheet, text);
        }
        n
    }

    fn written(n: &Names, text: &str, at: (u32, u32)) -> Result<String, Vec<String>> {
        let tree = crate::parse_formula(text).expect("parse");
        let w = n.write_out(&tree, 0, at.0, at.1);
        if w.unresolved.is_empty() {
            Ok(formualizer_parse::pretty::canonical_formula(&w.tree))
        } else {
            Err(w.unresolved.into_iter().map(|(name, _)| name).collect())
        }
    }

    #[test]
    fn a_relative_part_counts_from_a1_and_wraps() {
        let n = names(&[
            ("start", None, "P!$E1"),
            ("above", None, "P!$A1048576"),
            ("head", None, "P!A$4"),
        ]);
        assert_eq!(written(&n, "start>0", (9, 8)).unwrap(), "=P!$E9 > 0");
        assert_eq!(written(&n, "above", (5, 1)).unwrap(), "=P!$A4");
        assert_eq!(written(&n, "HEAD", (5, 8)).unwrap(), "=P!H$4");
    }

    #[test]
    fn a_rule_reads_its_own_sheet_first_and_a_name_reads_the_workbook() {
        let n = names(&[
            ("x", None, "Q!$A$2"),
            ("x", Some(0), "P!$A$3"),
            ("g", Some(0), "x+0"),
            ("only", Some(0), "P!$A$4"),
            ("h", None, "only+0"),
        ]);
        assert_eq!(written(&n, "x", (1, 1)).unwrap(), "=P!$A$3");
        assert_eq!(written(&n, "g", (1, 1)).unwrap(), "=Q!$A$2 + 0");
        assert_eq!(written(&n, "h", (1, 1)).unwrap_err(), ["h"]);
    }

    #[test]
    fn a_sheet_is_found_in_any_letters() {
        let sheets = ["Plan".to_string(), "Straße".to_string()];
        let tree = crate::parse_formula("SUM(plan!$A1,PLAN!B:B,'other'!C1)").expect("parse");
        let said = formualizer_parse::pretty::canonical_formula(&spell(&tree, &sheets));
        assert_eq!(said.replace(' ', ""), "=SUM(Plan!$A1,Plan!B:B,other!C1)");
    }

    /// Each of these refuses the rules that read it, by name, and nothing else.
    #[test]
    fn a_name_that_cannot_be_used_is_named() {
        let n = names(&[
            ("outside", None, "[1]Sheet1!$A$1"),
            ("table", None, "Table1[Amount]"),
            ("list", None, "{1,2,3}"),
            ("several", None, "P!$A$1:$A$2,P!$B$1"),
            ("sheets", None, "P:Q!$A$1"),
            ("bare", None, "$A$1"),
            ("broken", None, "SUM("),
            ("self", None, "self+1"),
            ("ping", None, "pong"),
            ("pong", None, "ping"),
            // Its own sheet cannot use it, and that still hides the workbook's.
            ("hidden", Some(0), "$A$1"),
            ("hidden", None, "P!$A$1"),
        ]);
        for name in
            ["outside", "table", "list", "several", "sheets", "bare", "broken", "self", "ping"]
        {
            assert_eq!(written(&n, name, (1, 1)).unwrap_err(), [name], "{name}");
        }
        assert_eq!(written(&n, "hidden", (1, 1)).unwrap_err(), ["hidden"]);
        assert_eq!(written(&n, "nowhere", (1, 1)).unwrap_err(), ["nowhere"]);
    }

    /// Thirty names, each the last one twice: a billion nodes if it were written out.
    #[test]
    fn names_that_double_are_stopped() {
        let mut n = names(&[("name_0", None, "P!$A$1")]);
        for i in 1..=30 {
            let last = i - 1;
            n.declare(&format!("name_{i}"), None, &format!("name_{last}+name_{last}"));
        }
        assert_eq!(written(&n, "name_30", (1, 1)).unwrap_err(), ["name_30"]);
        assert!(written(&n, "name_5", (1, 1)).is_ok());
    }
}
