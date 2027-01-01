//! One AST walk, everything FS-11 §3.2 step 2 asks a parse to collect — and **all** of it.
//!
//! FS-11 §3.3 step 3 is explicit that violations are "collected and reported together — never just
//! the first", and that is the whole reason this is an inspection rather than a refusal. The walk
//! answers with facts — which functions the expression calls, which of FS-11 §3.4's excluded
//! families it reaches, which of §3.2's three maxima it breaches, which dependency shapes the
//! parser produced — and never with a verdict. The analysis form of
//! [`crate::rendlio_recalc_v1_evaluate_formatting`] hands those facts to the managed side, which is
//! where FS-11's warning codes and exit codes live (§3.3, §3.7).
//!
//! The one thing the shim does decide is [`Inspection::refusal`], and it decides it because FS-11
//! §5.2 requires it to: `ERR_REFUSED` and `ERR_LIMIT` "are that call's per-rule refusals … the
//! adapter turns [one] into the populated `ExpressionRefusal` of §4", and §4 rule 1 says the same
//! from the managed side — everything §2.7 (c) rows 3 to 8 lists "arrives as a populated
//! `Refusal`". The verdict is still not a cell value and never becomes one: FS-04 §5.1 reads an
//! error operand as "this rule does not match this cell", so a `#NAME?` in the covered cells would
//! spell a refusal as "this rule silently matches nothing" — the opposite outcome from the same
//! input.

use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};

use crate::reanchor::children;
use crate::wire;

/// FS-11 §3.2's structural maxima, which "mirror the file format's own maxima".
///
/// All three are the shim's to enforce (ADR-019 decision 4). Measured in the spike's item 10:
/// `formualizer-parse` 3.1.2 accepts a 40,002-character formula and a 5,000-argument call, and
/// caps nesting at 72 rather than at 64 — so depths 65 to 71 are a band where this check is the
/// only one in force, and `crate::tests` pins both its edges.
pub const MAX_FORMULA_CHARS: usize = 8_192;
pub const MAX_NESTING_DEPTH: usize = 64;
pub const MAX_ARGS: usize = 255;

/// The most levels the tree of a cell's formula may have. `=A1+A2+…` has one for every operator, and that
/// is no nesting to the file format. Its 8,192 characters have room for 4,096 operators between two
/// values, so this is only the bound of what is nothing but signs, and of names that read names.
/// Everything that walks a tree takes a piece of the stack for each level, so the cells are read and
/// calculated on a stack that holds them ([`crate::with_room`]). A rule has no more than
/// [`MAX_NESTING_DEPTH`] and is read on the caller's.
pub const MAX_LEVELS: usize = 4_096;

/// FS-11 §3.4's excluded-by-design list, MINUS the clock row.
///
/// `NOW` and `TODAY` are bound to the conversion's own reference date, a value the caller chose and the
/// report states, so they are evaluated. Every other row is refused by name, before evaluation.
///
/// `EXCLUDED_IS_FS11_S34_MINUS_THE_CLOCK_ROW` in `crate::tests` holds this list against the FS's
/// own table, count and all.
pub const EXCLUDED: &[&str] = &[
    "RAND",
    "RANDBETWEEN",
    "RANDARRAY",
    "INFO",
    "CELL",
    "INDIRECT",
    "OFFSET",
    "RTD",
    "WEBSERVICE",
    "GETPIVOTDATA",
    "CUBEVALUE",
    "CUBEMEMBER",
    "CUBEMEMBERPROPERTY",
    "CUBERANKEDMEMBER",
    "CUBESET",
    "CUBESETCOUNT",
    "CUBEKPIMEMBER",
];

/// Whether `name`, as a file has it, is a function that Excel does not know by that name.
pub fn is_without_prefix(name: &str) -> bool {
    YOUNGER.iter().any(|younger| name.eq_ignore_ascii_case(younger))
}

/// Functions younger than the file format. Excel stores them behind `_xlfn.`, and a file that names one
/// without it holds a function Excel does not know: the cell is `#NAME?` until somebody types it again.
/// Each of them asked of Excel 16.0.20625 on 2026-12-30.
const YOUNGER: &[&str] = &[
    "ACOT",
    "ACOTH",
    "AGGREGATE",
    "ARABIC",
    "ARRAYTOTEXT",
    "BASE",
    "BETA.DIST",
    "BETA.INV",
    "BINOM.DIST",
    "BINOM.DIST.RANGE",
    "BINOM.INV",
    "BITAND",
    "BITLSHIFT",
    "BITOR",
    "BITRSHIFT",
    "BITXOR",
    "BYCOL",
    "BYROW",
    "CEILING.MATH",
    "CEILING.PRECISE",
    "CHISQ.DIST",
    "CHISQ.DIST.RT",
    "CHISQ.INV",
    "CHISQ.INV.RT",
    "CHISQ.TEST",
    "CHOOSECOLS",
    "CHOOSEROWS",
    "COMBINA",
    "CONCAT",
    "CONFIDENCE.NORM",
    "CONFIDENCE.T",
    "COT",
    "COTH",
    "COVARIANCE.P",
    "COVARIANCE.S",
    "CSC",
    "CSCH",
    "DAYS",
    "DECIMAL",
    "DETECTLANGUAGE",
    "DROP",
    "ENCODEURL",
    "ERF.PRECISE",
    "ERFC.PRECISE",
    "EXPAND",
    "EXPON.DIST",
    "F.DIST",
    "F.DIST.RT",
    "F.INV",
    "F.INV.RT",
    "F.TEST",
    "FIELDVALUE",
    "FILTERXML",
    "FLOOR.MATH",
    "FLOOR.PRECISE",
    "FORECAST.ETS",
    "FORECAST.LINEAR",
    "FORMULATEXT",
    "GAMMA",
    "GAMMA.DIST",
    "GAMMA.INV",
    "GAMMALN.PRECISE",
    "GAUSS",
    "GROUPBY",
    "HSTACK",
    "HYPGEOM.DIST",
    "IFNA",
    "IFS",
    "IMAGE",
    "IMCOSH",
    "IMCOT",
    "IMCSC",
    "IMSEC",
    "IMSINH",
    "IMTAN",
    "ISFORMULA",
    "ISOMITTED",
    "ISOWEEKNUM",
    "LAMBDA",
    "LET",
    "LOGNORM.DIST",
    "LOGNORM.INV",
    "MAKEARRAY",
    "MAP",
    "MAXIFS",
    "MINIFS",
    "MODE.MULT",
    "MODE.SNGL",
    "MUNIT",
    "NEGBINOM.DIST",
    "NORM.DIST",
    "NORM.INV",
    "NORM.S.DIST",
    "NORM.S.INV",
    "NUMBERVALUE",
    "PDURATION",
    "PERCENTILE.EXC",
    "PERCENTILE.INC",
    "PERCENTOF",
    "PERCENTRANK.EXC",
    "PERCENTRANK.INC",
    "PERMUTATIONA",
    "PHI",
    "PIVOTBY",
    "POISSON.DIST",
    "QUARTILE.EXC",
    "QUARTILE.INC",
    "RANDARRAY",
    "RANK.AVG",
    "RANK.EQ",
    "REDUCE",
    "REGEXEXTRACT",
    "REGEXREPLACE",
    "REGEXTEST",
    "RRI",
    "SCAN",
    "SEC",
    "SECH",
    "SEQUENCE",
    "SHEET",
    "SHEETS",
    "SKEW.P",
    "SORTBY",
    "STDEV.P",
    "STDEV.S",
    "STOCKHISTORY",
    "SWITCH",
    "T.DIST",
    "T.DIST.2T",
    "T.DIST.RT",
    "T.INV",
    "T.INV.2T",
    "T.TEST",
    "TAKE",
    "TEXTAFTER",
    "TEXTBEFORE",
    "TEXTJOIN",
    "TEXTSPLIT",
    "TOCOL",
    "TOROW",
    "TRANSLATE",
    "TRIMRANGE",
    "UNICHAR",
    "UNICODE",
    "UNIQUE",
    "VALUETOTEXT",
    "VAR.P",
    "VAR.S",
    "VSTACK",
    "WEBSERVICE",
    "WEIBULL.DIST",
    "WRAPCOLS",
    "WRAPROWS",
    "XLOOKUP",
    "XMATCH",
    "XOR",
    "Z.TEST",
];

/// Everything one parse of one expression tells the caller. Facts, not a verdict — see the module
/// header for why that distinction is load-bearing.
#[derive(Debug, Default, Clone, PartialEq, Eq)]
pub struct Inspection {
    /// Every function identifier the expression calls, upper-cased, sorted and deduplicated.
    /// FS-11 §3.3 step 1 unions these across the closure and subtracts the published profile.
    pub functions: Vec<String>,
    /// The subset of [`Self::functions`] that is on [`EXCLUDED`]. Carried separately because it
    /// is a different FS row with a different exit (§3.4's W6100 path, exit 2) from a function
    /// that is merely outside the profile.
    pub excluded: Vec<String>,
    /// Every defined name the expression reads that could not be written out, in source order,
    /// deduplicated, with the reason. FS-11 §3.2 step 3's W6104. Filled by [`crate::analyse`]
    /// from [`crate::names::Names::write_out`]; the walk itself knows no workbook.
    pub unresolved_names: Vec<(String, String)>,
    /// What the expression is built of that this shim does not hand to the engine, in words that
    /// can stand before "is outside the formatting profile".
    pub unsupported: Vec<String>,
    /// Every call with what it is given — [`crate::shape::calls`].
    pub calls: Vec<String>,
    /// Whether a reference names no sheet. In a rule it means the rule's own; a defined name that
    /// holds one is a file Excel does not open.
    pub sheetless: bool,
    /// `wire::FLAG_*`, OR-ed.
    pub flags: u32,
    /// `wire::LIMIT_*`, OR-ed. Every breach, not the first.
    pub limits: u32,
    /// The measured character count, so the caller can report it rather than re-count.
    pub length: usize,
    /// The deepest level reached, of functions and operators alike, SATURATING one past the most that
    /// is allowed — see [`inspect_to`] for why the walk stops descending there. Nothing may read it as
    /// an exact measurement once [`wire::LIMIT_LEVELS`] is set.
    pub depth: usize,
    /// How deep functions stand in functions, which is what the file format bounds.
    pub nesting: usize,
    /// The largest argument count of any call in the expression.
    pub max_args: usize,
}

/// Why the evaluating form may not answer for a prepared expression. `None` means it may.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Refusal {
    /// FS-11 §3.2: formula length, nesting depth or argument count over the maximum. W6109,
    /// exit 3 (invalid input).
    Structural(String),
    /// FS-11 §3.4's excluded-by-design list, or §3.3 step 2's other unconditional violations that
    /// are visible in one expression. The W6100/W6101/W6104/W6105 path, exit 2.
    Profile(String),
}

impl core::fmt::Display for Refusal {
    fn fmt(&self, f: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        match self {
            Refusal::Structural(m) | Refusal::Profile(m) => f.write_str(m),
        }
    }
}

impl Inspection {
    /// The one verdict this module draws. Structural breaches are named first because they are the
    /// input-validity row (exit 3) and the caller cannot trust anything measured over an over-long
    /// text.
    ///
    /// **Which of FS-11 §2.7 (c)'s rows are answered here.** Rows 3 to 8 are the engine-decided
    /// ones — §4's `ExpressionRefusalKind` marks exactly those six "Reported by the engine" — and
    /// five of them are visible in one parse: an external reference (3), an array constant (4), a
    /// structured table reference (5), an unresolvable name (6) and a structural-limit breach (8).
    /// Row 7, a parser rejection, has no `Inspection` to reach this method through and is carried
    /// by the analysis form's `parse_status` instead. Rows 1, 2 and 9 are **Rendlio's**: the
    /// profile check, the excluded-by-design check and the out-of-sheet re-anchoring check are
    /// decided against `spec/recalc-profile-v1.yaml` and the rule's `sqref`, neither of which the
    /// shim reads. §3.4's list is the one exception, and a deliberate one — it is `EXCLUDED` here
    /// as well, so an excluded function is refused by name at the boundary even if a caller never
    /// checks, which is the direction FS-11 §5.2 asks for ("where a shim detects one of them
    /// anyway it returns `ERR_REFUSED` naming the function").
    ///
    /// **Rows 4 and 5 are refused rather than merely flagged**, and that is this method's reading
    /// of a distinction the FS draws twice: §5.2 lists both among `ERR_REFUSED`'s rows and §4 rule
    /// 1 requires them as a populated `Refusal`. What the shim OBSERVES is still only what the
    /// parser built — an `Array` node and a `Table` node, which is what the two flags say and all
    /// they say. An array RESULT is the other half of row 4 and is caught where it is observed,
    /// at evaluation. Neither is a re-anchorable reference either: `reanchor::shift_reference`
    /// leaves a `Table` node exactly as parsed, so evaluating one would answer for the cell the
    /// rule was anchored at rather than for the cell being formatted.
    ///
    /// **An operator over several cells is not row 4.** Excel evaluates a rule as an array formula
    /// and so does the engine, pair by pair; [`crate::shape`] has the measurement. Only an array
    /// CONSTANT is refused, and Excel does not open a file that holds one in a rule.
    pub fn refusal(&self) -> Option<Refusal> {
        if self.limits != 0 {
            let mut parts = Vec::new();
            if self.limits & wire::LIMIT_LENGTH != 0 {
                parts.push(format!(
                    "formula is {} characters, over the limit of {MAX_FORMULA_CHARS}",
                    self.length
                ));
            }
            if self.limits & wire::LIMIT_DEPTH != 0 {
                parts.push(format!("nesting depth {} exceeds {MAX_NESTING_DEPTH}", self.nesting));
            }
            if self.limits & wire::LIMIT_LEVELS != 0 {
                parts.push(format!("more than {} operators one after the other", self.depth - 1));
            }
            if self.limits & wire::LIMIT_ARGS != 0 {
                parts.push(format!(
                    "a call takes {} arguments, over the limit of {MAX_ARGS}",
                    self.max_args
                ));
            }
            return Some(Refusal::Structural(parts.join("; ")));
        }

        let mut parts = Vec::new();
        if !self.excluded.is_empty() {
            parts.push(format!(
                "function{} {} excluded by design",
                if self.excluded.len() == 1 { "" } else { "s" },
                self.excluded.join(", ")
            ));
        }
        parts.extend(self.unreadable_parts());
        for (name, why) in &self.unresolved_names {
            parts.push(format!("the name {name} cannot be read: {why}"));
        }
        if parts.is_empty() {
            None
        } else {
            Some(Refusal::Profile(parts.join("; ")))
        }
    }

    /// Why a defined name with this text cannot take its name's place in a rule. An excluded
    /// function is not a reason here: written out, it is the rule's own and refused by its name.
    pub fn unreadable(&self) -> Option<String> {
        if let Some(Refusal::Structural(why)) = self.refusal() {
            return Some(why);
        }
        let parts = self.unreadable_parts();
        (!parts.is_empty()).then(|| parts.join("; "))
    }

    fn unreadable_parts(&self) -> Vec<String> {
        let mut parts = Vec::new();
        if self.flags & wire::FLAG_EXTERNAL_REFERENCE != 0 {
            parts.push("the expression carries an external reference".to_string());
        }
        if self.flags & wire::FLAG_ARRAY_LITERAL != 0 {
            parts.push("the expression carries an array constant".to_string());
        }
        if self.flags & wire::FLAG_STRUCTURED_REFERENCE != 0 {
            parts.push("the expression carries a structured table reference".to_string());
        }
        parts.extend(self.unsupported.iter().map(|what| format!("the expression holds {what}")));
        parts
    }
}

/// A function's name as the engine's registry and the published profile spell it. A file stores
/// the functions younger than Excel 2007 behind a prefix (`_xlfn.IFNA`).
pub fn plain_name(name: &str) -> String {
    let upper = name.to_ascii_uppercase();
    let plain = upper.strip_prefix("_XLFN.").unwrap_or(&upper);
    plain.strip_prefix("_XLWS.").unwrap_or(plain).to_string()
}

/// What is known of `text` before it is parsed.
pub fn measured(text: &str) -> Inspection {
    let mut i = Inspection { length: text.chars().count(), ..Default::default() };
    if i.length > MAX_FORMULA_CHARS {
        i.limits |= wire::LIMIT_LENGTH;
    }
    i
}

/// Walk the tree of a rule ([`inspect_to`]).
pub fn inspect(text: &str, ast: &ASTNode) -> Inspection {
    inspect_to(text, ast, MAX_NESTING_DEPTH)
}

/// Walk `ast` once and record everything. `text` is the source the caller parsed, measured in
/// CHARACTERS because FS-11 §3.2 states the maximum in characters and a UTF-8 byte count would
/// refuse a shorter formula written in a non-Latin script.
///
/// The walk descends one level past `most`, which is one level past the point where the answer stops
/// depending on anything below.
///
/// **This bound is a safety property, not an optimisation.** The walk is recursive and the engine's
/// parser is not the check people assume: it caps FUNCTION nesting at 72, and a binary-operator
/// chain — `=1+1+1+...`, which a legal `.xlsx` may carry in one cell — is not function nesting at
/// all, so the parser happily builds a tree thousands of levels deep. An unbounded walk over it
/// overflows the stack and ABORTS the process, which is precisely the defect ADR-019 §Items 4, 5
/// and 10 disqualified the alternative engine over ("a 9,002-character formula overflows the stack
/// and aborts the process"), and precisely the input FS-12's threat model names. Measured here
/// before it was fixed: `=RAND()+1+1+...` with 4,500 terms aborted the test host with
/// `has overflowed its stack`. **So nothing may walk a tree before this has.**
///
/// Stopping is sound rather than a compromise: reaching this depth has already set
/// [`wire::LIMIT_LEVELS`], a structural breach outranks everything else in [`Inspection::refusal`],
/// and the expression is therefore refused whatever the rest of the tree holds. What the caller
/// loses is the function inventory of a subtree inside an expression it may not evaluate.
pub fn inspect_to(text: &str, ast: &ASTNode, most: usize) -> Inspection {
    let mut i = measured(text);
    walk(ast, most, 0, 0, &mut i);

    if i.nesting > MAX_NESTING_DEPTH {
        i.limits |= wire::LIMIT_DEPTH;
    } else if i.depth > most {
        i.limits |= wire::LIMIT_LEVELS;
    }
    if i.max_args > MAX_ARGS {
        i.limits |= wire::LIMIT_ARGS;
    }

    i.functions.sort_unstable();
    i.functions.dedup();
    i.excluded.sort_unstable();
    i.excluded.dedup();
    i.unsupported.dedup();
    i
}

fn walk(node: &ASTNode, most: usize, depth: usize, nesting: usize, i: &mut Inspection) {
    let nesting = nesting + usize::from(matches!(node.node_type, ASTNodeType::Function { .. }));
    i.depth = i.depth.max(depth);
    i.nesting = i.nesting.max(nesting);
    if depth > most {
        return;
    }
    match &node.node_type {
        ASTNodeType::Function { name, args } => {
            let plain = plain_name(name);
            if plain.contains(':') {
                // The parser reads the start of `$A$1:INDEX(…)` as part of the function's name.
                i.unsupported.push("a reference an operator builds".to_string());
            }
            if is_without_prefix(name) {
                i.unsupported.push(format!("the function {plain} without the prefix _xlfn."));
            }
            if EXCLUDED.contains(&plain.as_str()) {
                i.excluded.push(plain.clone());
            }
            i.functions.push(plain);
            i.max_args = i.max_args.max(args.len());
        }
        ASTNodeType::Call { args, .. } => {
            i.max_args = i.max_args.max(args.len());
            i.unsupported.push("a call of a computed function".to_string());
        }
        // `@` and `#` are how Excel shows a formula and never how it stores one.
        ASTNodeType::UnaryOp { op, .. } if op == "@" || op == "#" => {
            i.unsupported.push(format!("the operator {op}"));
        }
        ASTNodeType::BinaryOp { op, .. } if matches!(op.as_str(), ":" | "," | " ") => {
            i.unsupported.push("a reference an operator builds".to_string());
        }
        ASTNodeType::Array(_) => i.flags |= wire::FLAG_ARRAY_LITERAL,
        ASTNodeType::Reference { reference, .. } => match reference {
            ReferenceType::External(_) => i.flags |= wire::FLAG_EXTERNAL_REFERENCE,
            ReferenceType::Table(_) => i.flags |= wire::FLAG_STRUCTURED_REFERENCE,
            ReferenceType::Cell3D { .. } | ReferenceType::Range3D { .. } => {
                i.unsupported.push("a reference over several sheets".to_string());
            }
            ReferenceType::Cell { sheet, .. } | ReferenceType::Range { sheet, .. } => {
                i.sheetless |= sheet.is_none();
            }
            ReferenceType::NamedRange(_) => {}
        },
        _ => {}
    }
    for child in children(node) {
        walk(child, most, depth + 1, nesting, i);
    }
}

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    fn of(text: &str) -> Inspection {
        let ast = formualizer_parse::parse(text).expect("parse");
        inspect(text, &ast)
    }

    /// `d` nested `IF(TRUE, ..., 0)` calls — the construction the spike's item-10 probe measured
    /// the parsers with, so the depths here and the depths in ADR-019 are the same numbers.
    pub(crate) fn nest(d: usize) -> String {
        let mut s = String::from("=");
        for _ in 0..d {
            s.push_str("IF(TRUE,");
        }
        s.push('1');
        for _ in 0..d {
            s.push_str(",0)");
        }
        s
    }

    #[test]
    fn the_function_inventory_is_upper_cased_sorted_and_deduplicated() {
        let i = of("=IF(and(A1,B1),sum(C1:C9),SUM(D1:D9))");
        assert_eq!(i.functions, vec!["AND", "IF", "SUM"]);
        assert!(i.excluded.is_empty());
        assert_eq!(i.refusal(), None);
    }

    /// The point of an inspection rather than a refusal: three violations of three different FS
    /// rows, all reported from one parse. A first-refusal preflight would name one of them.
    #[test]
    fn every_violation_is_collected_not_just_the_first() {
        let text = format!("=IF(RAND()<0.5,INDIRECT(\"A1\"),SUM({}))", vec!["1"; 300].join(","));
        let ast = formualizer_parse::parse(&text).expect("parse");
        let i = inspect(&text, &ast);
        assert_eq!(i.excluded, vec!["INDIRECT", "RAND"], "both, in one walk");
        assert_eq!(i.limits, wire::LIMIT_ARGS, "and the argument-count breach beside them");
        assert_eq!(i.max_args, 300);
    }

    /// A quoted string literal of `n` characters, `n + 2` characters wide — the shortest way to
    /// breach FS-11 §3.2's LENGTH maximum without also breaching its depth one, so the two rules
    /// are measured apart rather than together. No leading `=`: the caller places it.
    fn long_text(n: usize) -> String {
        format!("\"{}\"", "a".repeat(n))
    }

    /// A structural breach and a profile violation are two FS rows with two exits, so the refusal
    /// names the structural one: it is the input-validity row, and nothing measured over an
    /// invalid input is worth reporting as a profile fact.
    #[test]
    fn a_structural_breach_outranks_a_profile_violation_in_the_refusal() {
        let text = format!("=IF(RAND(),{},0)", long_text(MAX_FORMULA_CHARS));
        let ast = formualizer_parse::parse(&text).expect("parse");
        let i = inspect(&text, &ast);
        assert_eq!(i.excluded, vec!["RAND"], "the profile violation is still recorded");
        match i.refusal() {
            Some(Refusal::Structural(m)) => assert!(m.contains("8192"), "{m}"),
            other => panic!("{other:?}"),
        }
    }

    /// The regression pin for a defect this crate HAD: a binary-operator chain is not function
    /// nesting, the parser does not cap it, and an unbounded recursive walk over one aborted the
    /// process with `has overflowed its stack` — the exact failure ADR-019 §Items 4, 5 and 10
    /// disqualified the alternative engine over, and an input a legal `.xlsx` may carry in one
    /// cell. The walk is bounded ([`inspect_to`]); this drives a chain two orders of
    /// magnitude past the limit and asserts an ordinary refusal comes back.
    #[test]
    fn a_deep_binary_chain_is_refused_rather_than_overflowing_the_stack() {
        let text = format!("={}1", "1+".repeat(6_000));
        let ast =
            formualizer_parse::parse(&text).expect("the parser caps FUNCTION nesting, not this");
        let i = inspect(&text, &ast);
        assert_eq!(i.limits, wire::LIMIT_LENGTH | wire::LIMIT_LEVELS, "both breaches are recorded");
        assert_eq!(
            i.depth,
            MAX_NESTING_DEPTH + 1,
            "and the reported depth saturates rather than counting"
        );
        assert!(matches!(i.refusal(), Some(Refusal::Structural(_))));
    }

    /// Excel's 64 levels are functions in functions. A sum of 200 cells, one after the other, has none.
    #[test]
    fn operators_one_after_the_other_are_no_nesting_in_a_cell() {
        let limits = |text: &str| {
            let i = inspect_to(text, &formualizer_parse::parse(text).expect("parse"), MAX_LEVELS);
            (i.limits, i.nesting)
        };
        assert_eq!(limits(&format!("={}A1", "A1+".repeat(200))), (0, 0));
        assert_eq!(limits(&format!("={}{}", "A1+".repeat(200), &nest(9)[1..])), (0, 9));
    }

    /// FS-11 §3.2's three maxima, each on its own and each measured rather than asserted by name.
    #[test]
    fn each_of_the_three_structural_maxima_is_measured_separately() {
        let long = format!("={}", long_text(MAX_FORMULA_CHARS));
        let i = of(&long);
        assert_eq!(i.limits, wire::LIMIT_LENGTH, "one node, one rule broken");
        assert_eq!(i.length, long.chars().count());
        assert!(i.length > MAX_FORMULA_CHARS);

        // ...and the formula either side of the maximum, so the comparison is `>` and not `>=`.
        let at_limit = format!("={}", long_text(MAX_FORMULA_CHARS - 3));
        assert_eq!(at_limit.chars().count(), MAX_FORMULA_CHARS);
        assert_eq!(of(&at_limit).limits, 0, "8,192 characters is the maximum, not over it");

        let deep = nest(70);
        let i = of(&deep);
        assert_eq!(i.limits, wire::LIMIT_DEPTH, "the parser accepts 70; the shim does not");
        assert!(i.nesting > MAX_NESTING_DEPTH);

        let many = format!("=SUM({})", vec!["1"; 300].join(","));
        let i = of(&many);
        assert_eq!(i.limits, wire::LIMIT_ARGS);
        assert_eq!(i.max_args, 300);
    }

    /// The band the parser leaves entirely to the shim: **65 to 71** nested calls. The upstream
    /// refuses this construction from 72 on, and FS-11 §3.2's limit is 64, so between the two the
    /// shim's check is the only thing standing between the input and the engine. Both edges are
    /// measured, because the band is real only if 64 passes and the parser's own refusal is where
    /// this says it is.
    #[test]
    fn the_nesting_band_the_parser_leaves_to_the_shim_is_65_to_71() {
        for d in 65..=71 {
            let text = nest(d);
            let ast = formualizer_parse::parse(&text).unwrap_or_else(|e| {
                panic!("the parser accepts depth {d} — that is the band: {e:?}")
            });
            let i = inspect(&text, &ast);
            assert_eq!(i.limits, wire::LIMIT_DEPTH, "depth {d} must be refused by the shim");
        }

        let at_limit = nest(64);
        assert_eq!(of(&at_limit).limits, 0, "64 is FS-11 §3.2's maximum, not over it");

        let over = formualizer_parse::parse(nest(72)).expect_err("72 is the parser's own refusal");
        assert!(
            format!("{over:?}").contains("nesting too deep"),
            "the band ends at 71 because the parser itself refuses 72: {over:?}"
        );
    }

    /// TODAY and NOW are bound rather than refused — the one documented departure from §3.4.
    #[test]
    fn the_clock_functions_are_bound_and_the_rest_of_the_excluded_list_is_refused() {
        for f in ["=TODAY()", "=NOW()"] {
            let i = of(f);
            assert!(i.excluded.is_empty(), "{f} is bound to the reference date, not refused");
            assert_eq!(i.refusal(), None, "{f}");
        }
        for name in EXCLUDED {
            let text = format!("={name}()");
            let ast = formualizer_parse::parse(&text).expect("parse");
            let i = inspect(&text, &ast);
            assert_eq!(i.excluded, vec![name.to_string()], "{text}");
            assert!(matches!(i.refusal(), Some(Refusal::Profile(_))), "{text}");
        }
    }

    /// What Excel shows and never stores, and what no measurement covers.
    #[test]
    fn a_construct_the_engine_is_not_asked_about_is_named() {
        for (text, what) in [
            ("=SUM(Sheet1:Sheet2!$A$1)", "several sheets"),
            ("=SUM($A$1:INDEX($A$1:$A$9,3))", "operator builds"),
            ("=@$A$1:$A$3>1", "operator @"),
            ("=SUM($A$1#)", "operator #"),
        ] {
            match of(text).refusal() {
                Some(Refusal::Profile(m)) => assert!(m.contains(what), "{text}: {m}"),
                other => panic!("{text}: {other:?}"),
            }
        }
        // An operator over several cells is the engine's to answer, as Excel does.
        assert_eq!(of("=SUM($A$1:$A$3*$B$1:$B$3)>0").refusal(), None);
    }

    #[test]
    fn a_function_younger_than_the_file_format_loses_its_prefix() {
        assert_eq!(of("=_xlfn.IFNA(A1,0)").functions, ["IFNA"]);
        assert_eq!(of("=_xlfn._xlws.FILTER(A1:A3,B1:B3)").functions, ["FILTER"]);
    }

    /// The flag still says only what the parser built — an `Array` node — and the refusal is
    /// FS-11 §2.7 (c) row 4's, which §5.2 puts among `ERR_REFUSED`'s rows and §4 rule 1 requires
    /// as a populated `Refusal`. The two are asserted together because the distinction between
    /// them is exactly what the flag's own doc comment is about.
    #[test]
    fn an_array_constant_is_flagged_as_what_it_is_and_refused_as_row_4() {
        let i = of("=SUM({1,2;3,4})");
        assert_eq!(i.flags, wire::FLAG_ARRAY_LITERAL);
        match i.refusal() {
            Some(Refusal::Profile(m)) => assert!(m.contains("array constant"), "{m}"),
            other => panic!("FS-11 §2.7 (c) row 4 refuses an array formula: {other:?}"),
        }
    }

    #[test]
    fn a_structured_reference_and_an_external_one_are_both_refused() {
        // Row 5. A `Table` node is also the one reference shape `reanchor` cannot move, so
        // evaluating it would answer for the anchor rather than for the formatted cell.
        let structured = of("=SUM(Table1[Amount])");
        assert_eq!(structured.flags, wire::FLAG_STRUCTURED_REFERENCE);
        match structured.refusal() {
            Some(Refusal::Profile(m)) => assert!(m.contains("structured table reference"), "{m}"),
            other => panic!("FS-11 §2.7 (c) row 5 refuses a structured reference: {other:?}"),
        }

        let external = of("=[1]Sheet1!A1");
        assert_eq!(external.flags, wire::FLAG_EXTERNAL_REFERENCE);
        match external.refusal() {
            Some(Refusal::Profile(m)) => assert!(m.contains("external reference"), "{m}"),
            other => panic!("FS-11 §3.3 step 2 refuses an external reference: {other:?}"),
        }
    }
}
