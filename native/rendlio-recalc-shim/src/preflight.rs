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

/// FS-11 §3.4's excluded-by-design list, MINUS the clock row.
///
/// The clock row is the one documented departure from §3.4 in this scope and it is a departure in
/// the safe direction: §3.4 excludes `NOW`/`TODAY` because "strict-v1 freezes the clock, so
/// evaluating them would silently disagree with any live Excel session", and this scope binds them
/// to the conversion's own reference date instead — a value the caller chose and the compat report
/// can state — rather than to a wall clock nobody declared. Every other row is refused by name,
/// before evaluation, exactly as §3.4 requires.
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
    /// Every named range the expression references that the workbook has no definition for, in
    /// source order, deduplicated. FS-11 §3.2 step 3's W6104.
    pub unresolved_names: Vec<String>,
    /// `wire::FLAG_*`, OR-ed.
    pub flags: u32,
    /// `wire::LIMIT_*`, OR-ed. Every breach, not the first.
    pub limits: u32,
    /// The measured character count, so the caller can report it rather than re-count.
    pub length: usize,
    /// The deepest nesting reached, SATURATING at [`MAX_NESTING_DEPTH`] + 1 — see [`inspect`] for
    /// why the walk stops descending there. A value of `MAX_NESTING_DEPTH + 1` therefore means
    /// "deeper than the limit" rather than "exactly 65 deep", and nothing may read it as an exact
    /// measurement once [`wire::LIMIT_DEPTH`] is set.
    pub depth: usize,
    /// The largest argument count of any call in the expression.
    pub max_args: usize,
    /// Every construct that can make the value depend on the cell the expression is evaluated AT,
    /// in source order: a reference with a relative row or column, an argument-less `ROW()` or
    /// `COLUMN()`, and the implicit-intersection operator `@`. Those three are the engine's own:
    /// the interpreter shifts a relative axis by the evaluated cell, its function contracts mark
    /// `ROW` and `COLUMN` at arity 0 — and no other function — `PlacementDependent`, and `@` picks
    /// the operand's cell in the evaluated cell's row or column.
    ///
    /// **Not on the wire, and not a refusal here.** The conditional-formatting route is entitled to
    /// every one of them: FS-04 §5.1's Δ re-anchors a relative reference, and the evaluated cell is
    /// the interpreter's origin. A defined name's text is the case that is not, because the shim
    /// evaluates it once, at a cell that is no reader's — see `eval_text`, which refuses on this
    /// list (FS-11 OPEN-22). Complete only up to [`MAX_WALK_DEPTH`], which is enough: deeper than
    /// that, [`Inspection::refusal`] has already refused the expression.
    pub position_dependent: Vec<String>,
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
                parts.push(format!("nesting depth {} exceeds {MAX_NESTING_DEPTH}", self.depth));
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
        if self.flags & wire::FLAG_EXTERNAL_REFERENCE != 0 {
            parts.push("the expression carries an external reference".to_string());
        }
        if self.flags & wire::FLAG_ARRAY_LITERAL != 0 {
            parts.push("the expression carries an array constant".to_string());
        }
        if self.flags & wire::FLAG_STRUCTURED_REFERENCE != 0 {
            parts.push("the expression carries a structured table reference".to_string());
        }
        if !self.unresolved_names.is_empty() {
            parts
                .push(format!("the workbook defines no name {}", self.unresolved_names.join(", ")));
        }
        if parts.is_empty() {
            None
        } else {
            Some(Refusal::Profile(parts.join("; ")))
        }
    }
}

/// The deepest the walk will descend. One level past [`MAX_NESTING_DEPTH`], which is one level
/// past the point where the answer stops depending on anything below.
///
/// **This bound is a safety property, not an optimisation.** The walk is recursive and the engine's
/// parser is not the check people assume: it caps FUNCTION nesting at 72, and a binary-operator
/// chain — `=1+1+1+...`, which a legal `.xlsx` may carry in one cell — is not function nesting at
/// all, so the parser happily builds a tree thousands of levels deep. An unbounded walk over it
/// overflows the stack and ABORTS the process, which is precisely the defect ADR-019 §Items 4, 5
/// and 10 disqualified the alternative engine over ("a 9,002-character formula overflows the stack
/// and aborts the process"), and precisely the input FS-12's threat model names. Measured here
/// before it was fixed: `=RAND()+1+1+...` with 4,500 terms aborted the test host with
/// `has overflowed its stack`.
///
/// Stopping is sound rather than a compromise: reaching this depth has already set
/// [`wire::LIMIT_DEPTH`], a structural breach outranks everything else in [`Inspection::refusal`],
/// and the expression is therefore refused whatever the rest of the tree holds. What the caller
/// loses is the function inventory of a subtree inside an expression it may not evaluate.
const MAX_WALK_DEPTH: usize = MAX_NESTING_DEPTH + 1;

/// Walk `ast` once and record everything. `text` is the source the caller parsed, measured in
/// CHARACTERS because FS-11 §3.2 states the maximum in characters and a UTF-8 byte count would
/// refuse a shorter formula written in a non-Latin script.
///
/// `name_is_defined` answers whether the loaded workbook defines a name, so the walk can flag
/// FS-11 §3.2 step 3's unresolvable ones. It is a callback rather than a set because the answer
/// depends on the scope the expression is anchored in, which is the request's business.
///
/// The descent is bounded — see [`MAX_WALK_DEPTH`], which is a stack-safety property.
pub fn inspect(text: &str, ast: &ASTNode, name_is_defined: &dyn Fn(&str) -> bool) -> Inspection {
    let mut i = Inspection { length: text.chars().count(), ..Default::default() };
    if i.length > MAX_FORMULA_CHARS {
        i.limits |= wire::LIMIT_LENGTH;
    }
    walk(ast, 0, &mut i, name_is_defined);

    if i.depth > MAX_NESTING_DEPTH {
        i.limits |= wire::LIMIT_DEPTH;
    }
    if i.max_args > MAX_ARGS {
        i.limits |= wire::LIMIT_ARGS;
    }

    i.functions.sort_unstable();
    i.functions.dedup();
    i.excluded.sort_unstable();
    i.excluded.dedup();
    i.unresolved_names.dedup();
    i.position_dependent.dedup();
    i
}

/// Whether a reference's address depends on the cell it is evaluated at: a row or column written
/// without `$`. An OPEN axis — the row of `$C:$C`, the column of `$11:$11` — is not relative,
/// because it spans the sheet from wherever it is read; only a present axis can be shifted.
fn is_relative(reference: &ReferenceType) -> bool {
    let relative = |at: &Option<u32>, abs: &bool| at.is_some() && !abs;
    match reference {
        ReferenceType::Cell { row_abs, col_abs, .. }
        | ReferenceType::Cell3D { row_abs, col_abs, .. } => !row_abs || !col_abs,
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
        }
        | ReferenceType::Range3D {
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
            relative(start_row, start_row_abs)
                || relative(start_col, start_col_abs)
                || relative(end_row, end_row_abs)
                || relative(end_col, end_col_abs)
        }
        ReferenceType::External(_) | ReferenceType::Table(_) | ReferenceType::NamedRange(_) => {
            false
        }
    }
}

fn walk(node: &ASTNode, depth: usize, i: &mut Inspection, name_is_defined: &dyn Fn(&str) -> bool) {
    i.depth = i.depth.max(depth);
    if depth >= MAX_WALK_DEPTH {
        return;
    }
    match &node.node_type {
        ASTNodeType::Function { name, args } => {
            let upper = name.to_ascii_uppercase();
            if EXCLUDED.contains(&upper.as_str()) {
                i.excluded.push(upper.clone());
            }
            if args.is_empty() && (upper == "ROW" || upper == "COLUMN") {
                i.position_dependent.push(format!("{upper}()"));
            }
            i.functions.push(upper);
            i.max_args = i.max_args.max(args.len());
            for a in args {
                walk(a, depth + 1, i, name_is_defined);
            }
        }
        ASTNodeType::Call { callee, args } => {
            i.max_args = i.max_args.max(args.len());
            walk(callee, depth + 1, i, name_is_defined);
            for a in args {
                walk(a, depth + 1, i, name_is_defined);
            }
        }
        ASTNodeType::UnaryOp { op, expr } => {
            // Every `@`, including one over a single cell, which reads nothing positional: the
            // walk lists the operator rather than reasoning about the extent of its operand.
            if op == "@" {
                i.position_dependent.push("the implicit-intersection operator @".to_string());
            }
            walk(expr, depth + 1, i, name_is_defined)
        }
        ASTNodeType::BinaryOp { left, right, .. } => {
            walk(left, depth + 1, i, name_is_defined);
            walk(right, depth + 1, i, name_is_defined);
        }
        ASTNodeType::Array(rows) => {
            i.flags |= wire::FLAG_ARRAY_LITERAL;
            for r in rows {
                for a in r {
                    walk(a, depth + 1, i, name_is_defined);
                }
            }
        }
        ASTNodeType::Reference { reference, .. } => match reference {
            ReferenceType::External(_) => i.flags |= wire::FLAG_EXTERNAL_REFERENCE,
            ReferenceType::Table(_) => i.flags |= wire::FLAG_STRUCTURED_REFERENCE,
            ReferenceType::NamedRange(name) => {
                if !name_is_defined(name) {
                    i.flags |= wire::FLAG_UNRESOLVED_NAME;
                    i.unresolved_names.push(name.clone());
                }
            }
            ReferenceType::Cell { .. }
            | ReferenceType::Range { .. }
            | ReferenceType::Cell3D { .. }
            | ReferenceType::Range3D { .. } => {
                if is_relative(reference) {
                    i.position_dependent.push(reference.to_string());
                }
            }
        },
        ASTNodeType::Literal(_) | ASTNodeType::Omitted => {}
    }
}

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    fn every_name_defined(_: &str) -> bool {
        true
    }

    fn no_name_defined(_: &str) -> bool {
        false
    }

    fn of(text: &str) -> Inspection {
        let ast = formualizer_parse::parse(text).expect("parse");
        inspect(text, &ast, &every_name_defined)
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
        let i = inspect(&text, &ast, &every_name_defined);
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
        let i = inspect(&text, &ast, &every_name_defined);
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
    /// cell. The walk is bounded at [`MAX_WALK_DEPTH`]; this drives a chain two orders of
    /// magnitude past the limit and asserts an ordinary refusal comes back.
    #[test]
    fn a_deep_binary_chain_is_refused_rather_than_overflowing_the_stack() {
        let text = format!("={}1", "1+".repeat(6_000));
        let ast =
            formualizer_parse::parse(&text).expect("the parser caps FUNCTION nesting, not this");
        let i = inspect(&text, &ast, &every_name_defined);
        assert_ne!(i.limits & wire::LIMIT_DEPTH, 0, "the depth breach is recorded");
        assert_eq!(
            i.depth, MAX_WALK_DEPTH,
            "and the reported depth saturates rather than counting"
        );
        assert!(matches!(i.refusal(), Some(Refusal::Structural(_))));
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
        assert!(i.depth > MAX_NESTING_DEPTH);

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
            let i = inspect(&text, &ast, &every_name_defined);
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
            let i = inspect(&text, &ast, &every_name_defined);
            assert_eq!(i.excluded, vec![name.to_string()], "{text}");
            assert!(matches!(i.refusal(), Some(Refusal::Profile(_))), "{text}");
        }
    }

    /// The facts `eval_text` refuses a defined name's text on (RE-1461), and nothing that is not
    /// one. The open axis is the case worth pinning by itself: `C:C` is relative in its column and
    /// `$C:$C` is not relative at all, though neither writes a row.
    ///
    /// None of it is a refusal HERE: the conditional-formatting route evaluates every one of these
    /// per cell, re-anchored by FS-04 §5.1's Δ, and a refusal drawn on this list would take every
    /// Gantt bar rule with it.
    #[test]
    fn the_constructs_that_read_the_evaluated_cell_are_listed_and_nothing_else() {
        for (text, expected) in [
            ("=$B11<=D$10", vec!["$B11", "D$10"]),
            ("=SUM(C:C)+SUM($C:$C)", vec!["C:C"]),
            ("=SUM(11:11)+SUM($11:$11)", vec!["11:11"]),
            ("=ROW()+COLUMN()+ROW($A$1)+COLUMN(A1)", vec!["ROW()", "COLUMN()", "A1"]),
            ("=@$C$11:$C$12", vec!["the implicit-intersection operator @"]),
            ("=Sheet1!$C$11+ROWS($A$1:$A$9)", vec![]),
        ] {
            let i = of(text);
            assert_eq!(i.position_dependent, expected, "{text}");
            assert_eq!(i.refusal(), None, "{text}: a fact, never a refusal on this route");
        }
    }

    #[test]
    fn an_unresolvable_name_is_flagged_and_named() {
        let text = "=SUM(SalesTotal)";
        let ast = formualizer_parse::parse(text).expect("parse");

        let known = inspect(text, &ast, &every_name_defined);
        assert_eq!(known.flags, 0);
        assert_eq!(known.refusal(), None);

        let unknown = inspect(text, &ast, &no_name_defined);
        assert_eq!(unknown.flags, wire::FLAG_UNRESOLVED_NAME);
        assert_eq!(unknown.unresolved_names, vec!["SalesTotal"]);
        match unknown.refusal() {
            Some(Refusal::Profile(m)) => assert!(m.contains("SalesTotal"), "{m}"),
            other => panic!("{other:?}"),
        }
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
