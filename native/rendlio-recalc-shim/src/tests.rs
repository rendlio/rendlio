//! The crate's own tests, driving the exported symbols the C# side will P/Invoke rather than a
//! parallel Rust path — the `rlib` half of `crate-type` exists for exactly that.
//!
//! One test departs from that rule and says so where it sits:
//! `a_fault_and_an_array_are_refusals_rather_than_cell_values` drives `write_value` directly,
//! because reaching its two arms through the ABI would mean picking a formula on a guess about what
//! this engine faults on.

use super::*;

/// 2026-09-11T00:00:00Z. The WI's reference date, and a date far enough from every anchor that a
/// sign error in the serial arithmetic cannot pass.
const REFERENCE_EPOCH: i64 = 1_789_084_800;

/// 2000-01-01T00:00:00Z — FS-11 §3.5's `FrozenNow`, and the instant ADR-019 §Isolation measured
/// `TODAY()` at. Its serial is the control for the two below.
const ADR_ANCHOR_EPOCH: i64 = 946_684_800;

/// The 1900-system serial of 2000-01-01, measured in ADR-019 §Isolation ("`TODAY()` and `NOW()`
/// both `num:36526` under a 2000-01-01 injection").
const ADR_ANCHOR_SERIAL_1900: f64 = 36_526.0;

/// The 1900-system serial of 2026-09-11: 36,526 + 9,497 days to 2026-01-01 + 253 days to
/// September 11.
const REFERENCE_SERIAL_1900: f64 = 46_276.0;

/// The same date in the 1904 system. The two systems differ by a fixed 1,462 days for any date
/// after 1904-01-01, so this is the row above minus 1,462 rather than a second hand computation.
const REFERENCE_SERIAL_1904: f64 = REFERENCE_SERIAL_1900 - 1_462.0;

// -- blob builders ------------------------------------------------------------------------------

fn options_at(epoch: i64) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_OPTIONS.to_le_bytes());
    v.extend_from_slice(&epoch.to_le_bytes());
    v.extend_from_slice(&3u32.to_le_bytes());
    v.extend_from_slice(b"UTC");
    v.extend_from_slice(&0u64.to_le_bytes());
    v
}

fn options() -> Vec<u8> {
    options_at(REFERENCE_EPOCH)
}

/// A one-sheet numeric grid, written through the wire format rather than through the Rust API, so
/// the codec is on the path of every test below.
fn numeric_workbook(cells: &[(u32, u32, f64)], date_system: u8) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_WORKBOOK.to_le_bytes());
    v.push(date_system);
    v.extend_from_slice(&1u32.to_le_bytes());
    v.extend_from_slice(&6u32.to_le_bytes());
    v.extend_from_slice(b"Sheet1");
    v.extend_from_slice(&(cells.len() as u32).to_le_bytes());
    v.extend(core::iter::repeat_n(wire::KIND_NUMBER, cells.len()));
    for (_, _, n) in cells {
        v.extend_from_slice(&n.to_le_bytes());
    }
    for _ in 0..=cells.len() {
        v.extend_from_slice(&0u32.to_le_bytes());
    }
    v.extend_from_slice(&0u32.to_le_bytes()); // empty string pool
    for (r, c, _) in cells {
        v.extend_from_slice(&r.to_le_bytes());
        v.extend_from_slice(&c.to_le_bytes());
    }
    v.extend_from_slice(&0u32.to_le_bytes()); // no defined names
    v
}

/// D10:H10 = 2026-03-15..19, B11:C11 = task 1, B12:C12 = task 2 — the grid ADR-019's probes
/// measured the Gantt rule over.
fn gantt_workbook() -> Vec<u8> {
    let mut cells: Vec<(u32, u32, f64)> = Vec::new();
    for i in 0..5u32 {
        cells.push((10, 4 + i, 46096.0 + f64::from(i)));
    }
    cells.push((11, 2, 46096.0));
    cells.push((11, 3, 46098.0));
    cells.push((12, 2, 46099.0));
    cells.push((12, 3, 46100.0));
    numeric_workbook(&cells, wire::DATE_SYSTEM_1900)
}

/// The Gantt grid plus exactly ONE defined name, so a name the shim cannot model can be shown to
/// leave every rule that does not read it alone.
fn gantt_with_name(name: &str, is_formula: bool, text: &str) -> Vec<u8> {
    let mut v = gantt_workbook();
    v.truncate(v.len() - 4); // the trailing "no defined names" word
    v.extend_from_slice(&1u32.to_le_bytes());
    v.extend_from_slice(&(name.len() as u32).to_le_bytes());
    v.extend_from_slice(name.as_bytes());
    v.extend_from_slice(&wire::SCOPE_WORKBOOK.to_le_bytes());
    v.push(u8::from(is_formula));
    v.extend_from_slice(&(text.len() as u32).to_le_bytes());
    v.extend_from_slice(text.as_bytes());
    v
}

/// The Gantt grid plus several definitions of ONE name, each with its own scope — a sheet index,
/// or `wire::SCOPE_WORKBOOK` — so a sheet-scoped name and its workbook-scoped twin can be sent
/// together, in either order.
fn gantt_with_scoped_name(name: &str, definitions: &[(u32, bool, &str)]) -> Vec<u8> {
    let named: Vec<_> = definitions
        .iter()
        .map(|&(scope, is_formula, text)| (name, scope, is_formula, text))
        .collect();
    gantt_with_names(&named)
}

/// The Gantt grid plus any defined names, in the order given — `(name, scope, is_formula, text)`,
/// the scope a sheet index or `wire::SCOPE_WORKBOOK`.
fn gantt_with_names(definitions: &[(&str, u32, bool, &str)]) -> Vec<u8> {
    let mut v = gantt_workbook();
    v.truncate(v.len() - 4); // the trailing "no defined names" word
    v.extend_from_slice(&(definitions.len() as u32).to_le_bytes());
    for (name, scope, is_formula, text) in definitions {
        v.extend_from_slice(&(name.len() as u32).to_le_bytes());
        v.extend_from_slice(name.as_bytes());
        v.extend_from_slice(&scope.to_le_bytes());
        v.push(u8::from(*is_formula));
        v.extend_from_slice(&(text.len() as u32).to_le_bytes());
        v.extend_from_slice(text.as_bytes());
    }
    v
}

/// One sheet, one cell at A1 holding an ERROR whose kind code is `code` — the input class that
/// exercises the wire's error-kind table in both directions.
fn error_cell_workbook(code: f64) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_WORKBOOK.to_le_bytes());
    v.push(wire::DATE_SYSTEM_1900);
    v.extend_from_slice(&1u32.to_le_bytes()); // one sheet
    v.extend_from_slice(&6u32.to_le_bytes());
    v.extend_from_slice(b"Sheet1");
    v.extend_from_slice(&1u32.to_le_bytes()); // one cell
    v.push(wire::KIND_ERROR);
    v.extend_from_slice(&code.to_le_bytes());
    for _ in 0..=1u32 {
        v.extend_from_slice(&0u32.to_le_bytes()); // string offsets
    }
    v.extend_from_slice(&0u32.to_le_bytes()); // empty string pool
    v.extend_from_slice(&1u32.to_le_bytes()); // row
    v.extend_from_slice(&1u32.to_le_bytes()); // column
    v.extend_from_slice(&0u32.to_le_bytes()); // no defined names
    v
}

/// The expression field of a formatting request: a text to parse, or a token an analysis returned.
#[derive(Clone, Copy)]
enum Expression<'a> {
    Text(&'a str),
    Prepared(u32),
}

/// The ONE request FS-11 §5.2 gives this scope, in whichever form the cell list selects: empty is
/// the analysis form, non-empty the evaluating one. Built by hand here, rather than through a
/// helper the crate exports, so the bytes the C# side will send are the bytes under test.
fn formatting_request(
    sheet: u32,
    anchor: (u32, u32),
    expression: Expression<'_>,
    cells: &[(u32, u32)],
) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_FORMATTING.to_le_bytes());
    v.extend_from_slice(&sheet.to_le_bytes());
    v.extend_from_slice(&anchor.0.to_le_bytes());
    v.extend_from_slice(&anchor.1.to_le_bytes());
    match expression {
        Expression::Text(formula) => {
            v.push(wire::EXPR_TEXT);
            v.extend_from_slice(&(formula.len() as u32).to_le_bytes());
            v.extend_from_slice(formula.as_bytes());
        }
        Expression::Prepared(id) => {
            v.push(wire::EXPR_PREPARED);
            v.extend_from_slice(&id.to_le_bytes());
        }
    }
    v.extend_from_slice(&(cells.len() as u32).to_le_bytes());
    for (r, c) in cells {
        v.extend_from_slice(&r.to_le_bytes());
        v.extend_from_slice(&c.to_le_bytes());
    }
    v
}

// -- response readers ---------------------------------------------------------------------------

/// What the ANALYSIS form answered, decoded.
#[derive(Debug)]
struct PreparedResponse {
    id: u32,
    flags: u32,
    limits: u32,
    parse_status: u32,
    length: u32,
    depth: u32,
    max_args: u32,
    extent: reanchor::Extent,
    functions: Vec<String>,
    excluded: Vec<String>,
    unresolved: Vec<String>,
}

fn read_prepared(buf: &RBuf) -> PreparedResponse {
    let bytes = unsafe { core::slice::from_raw_parts(buf.ptr, buf.len) };
    let mut r = wire::Reader::new(bytes);
    r.expect_magic(wire::MAGIC_PREPARED).expect("magic");
    let id = r.u32().expect("id");
    let flags = r.u32().expect("flags");
    let limits = r.u32().expect("limits");
    let parse_status = r.u32().expect("parse status");
    let length = r.u32().expect("length");
    let depth = r.u32().expect("depth");
    let max_args = r.u32().expect("max args");
    let extent = reanchor::Extent {
        min_row: r.i32().expect("min row offset"),
        max_row: r.i32().expect("max row offset"),
        min_col: r.i32().expect("min col offset"),
        max_col: r.i32().expect("max col offset"),
    };
    let strings = |r: &mut wire::Reader<'_>| {
        let n = r.u32().expect("count");
        (0..n).map(|_| r.string().expect("string")).collect::<Vec<_>>()
    };
    let functions = strings(&mut r);
    let excluded = strings(&mut r);
    let unresolved = strings(&mut r);
    assert!(r.at_end(), "the prepared response is exactly as long as its fields");
    PreparedResponse {
        id,
        flags,
        limits,
        parse_status,
        length,
        depth,
        max_args,
        extent,
        functions,
        excluded,
        unresolved,
    }
}

/// What `engine_info` answered — FS-11 §4's `EngineInfo`, decoded.
fn read_engine_info(buf: &RBuf) -> (String, String, u32) {
    let bytes = unsafe { core::slice::from_raw_parts(buf.ptr, buf.len) };
    let mut r = wire::Reader::new(bytes);
    r.expect_magic(wire::MAGIC_ENGINE_INFO).expect("magic");
    let name = r.string().expect("name");
    let version = r.string().expect("version");
    let abi = r.u32().expect("abi version");
    assert!(r.at_end(), "the engine-info response is exactly as long as its three fields");
    (name, version, abi)
}

/// The kind plane of a value payload.
fn kinds_of(buf: &RBuf, n: usize) -> Vec<u8> {
    let bytes = unsafe { core::slice::from_raw_parts(buf.ptr, buf.len) };
    bytes[wire::VALUE_HEADER_BYTES..wire::VALUE_HEADER_BYTES + n].to_vec()
}

/// The number plane of a value payload.
fn numbers_of(buf: &RBuf, n: usize) -> Vec<f64> {
    let bytes = unsafe { core::slice::from_raw_parts(buf.ptr, buf.len) };
    let base = wire::VALUE_HEADER_BYTES + n;
    (0..n)
        .map(|i| f64::from_le_bytes(bytes[base + i * 8..base + i * 8 + 8].try_into().unwrap()))
        .collect()
}

fn bytes_of(buf: &RBuf) -> Vec<u8> {
    unsafe { core::slice::from_raw_parts(buf.ptr, buf.len) }.to_vec()
}

fn last_error(engine: *mut c_void) -> String {
    unsafe {
        let mut b = RBuf::empty();
        rendlio_recalc_v1_last_error(engine, &mut b);
        let s = String::from_utf8_lossy(core::slice::from_raw_parts(b.ptr, b.len)).into_owned();
        rendlio_recalc_v1_free(&mut b);
        if s.is_empty() {
            BOOTSTRAP_ERROR.with(|x| x.borrow().clone())
        } else {
            s
        }
    }
}

/// A live engine and workbook, plus the teardown every test owes them.
struct Session {
    engine: *mut c_void,
    wb: *mut c_void,
}

impl Session {
    fn open(options: &[u8], workbook: &[u8]) -> Self {
        unsafe {
            let mut engine: *mut c_void = core::ptr::null_mut();
            assert_eq!(
                rendlio_recalc_v1_create(options.as_ptr(), options.len(), &mut engine),
                OK,
                "create: {}",
                last_error(core::ptr::null_mut())
            );
            let mut wb: *mut c_void = core::ptr::null_mut();
            assert_eq!(
                rendlio_recalc_v1_load_workbook(engine, workbook.as_ptr(), workbook.len(), &mut wb),
                OK,
                "load: {}",
                last_error(engine)
            );
            Self { engine, wb }
        }
    }

    fn gantt() -> Self {
        Self::open(&options(), &gantt_workbook())
    }

    /// The raw call, in whichever form `cells` selects.
    fn call(
        &self,
        anchor: (u32, u32),
        expression: Expression<'_>,
        cells: &[(u32, u32)],
    ) -> (c_int, RBuf) {
        let q = formatting_request(0, anchor, expression, cells);
        let mut out = RBuf::empty();
        let status = unsafe {
            rendlio_recalc_v1_evaluate_formatting(self.wb, q.as_ptr(), q.len(), &mut out)
        };
        (status, out)
    }

    /// The ANALYSIS form: status **and** payload, because FS-11 §5.2 has this form answer with
    /// both — a per-rule refusal is a status beside a payload that says every reason for it.
    fn analyse(&self, anchor: (u32, u32), formula: &str) -> (c_int, PreparedResponse) {
        let (status, mut out) = self.call(anchor, Expression::Text(formula), &[]);
        assert!(
            !out.ptr.is_null(),
            "the analysis form answers with a payload whatever its status; {formula} returned \
             {status} and nothing: {}",
            last_error(self.engine)
        );
        let parsed = read_prepared(&out);
        unsafe { rendlio_recalc_v1_free(&mut out) };
        (status, parsed)
    }

    /// The analysis form for an expression expected to pass the preflight.
    fn prepare(&self, anchor: (u32, u32), formula: &str) -> PreparedResponse {
        let (status, parsed) = self.analyse(anchor, formula);
        assert_eq!(status, OK, "analyse {formula}: {}", last_error(self.engine));
        parsed
    }

    /// The EVALUATING form, by the token an analysis returned.
    fn evaluate(
        &self,
        anchor: (u32, u32),
        id: u32,
        cells: &[(u32, u32)],
    ) -> Result<RBuf, (c_int, String)> {
        let (status, out) = self.call(anchor, Expression::Prepared(id), cells);
        if status == OK {
            Ok(out)
        } else {
            assert!(out.ptr.is_null(), "a refused or faulting evaluation writes no values");
            assert_eq!(out.len, 0, "a refused or faulting evaluation writes no values");
            Err((status, last_error(self.engine)))
        }
    }

    /// Analyse one expression and evaluate it over `cells`, the ordinary happy path.
    fn run(&self, anchor: (u32, u32), formula: &str, cells: &[(u32, u32)]) -> RBuf {
        let p = self.prepare(anchor, formula);
        assert_eq!(p.parse_status, PARSE_ACCEPTED, "{formula}");
        self.evaluate(anchor, p.id, cells)
            .unwrap_or_else(|(s, m)| panic!("{formula}: status {s}, {m}"))
    }
}

impl Drop for Session {
    fn drop(&mut self) {
        unsafe {
            rendlio_recalc_v1_destroy_wb(self.wb);
            rendlio_recalc_v1_destroy(self.engine);
        }
    }
}

// -- the tests ----------------------------------------------------------------------------------

/// The whole ABI, end to end, over the rule RE-1153's inventory is built around: create, load,
/// prepare, evaluate, free, destroy. The truth table is the five covered cells of a Gantt bar.
#[test]
fn the_gantt_rule_evaluates_through_the_c_abi() {
    let s = Session::gantt();
    let cells = [(11u32, 4u32), (11, 5), (11, 7), (12, 4), (12, 7)];
    let mut out = s.run((11, 4), "=AND($B11<=D$10,D$10<=$C11)", &cells);
    assert_eq!(
        kinds_of(&out, cells.len()),
        vec![
            wire::KIND_BOOL_TRUE,
            wire::KIND_BOOL_TRUE,
            wire::KIND_BOOL_FALSE,
            wire::KIND_BOOL_FALSE,
            wire::KIND_BOOL_TRUE,
        ],
        "the five-cell truth table of the Gantt bar rule"
    );
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// `ROW()` and `COLUMN()` answer for the evaluated cell, never for the anchor — the property the
/// re-anchoring walk deliberately does NOT touch, because the interpreter's origin already carries
/// it. Both are in this scope's inventory and both appear in real Gantt templates.
#[test]
fn row_and_column_read_the_evaluated_cell() {
    let s = Session::gantt();
    let cells = [(11u32, 4u32), (12, 7)];
    for (formula, expected) in [("=ROW()", [11.0, 12.0]), ("=COLUMN()", [4.0, 7.0])] {
        let mut out = s.run((11, 4), formula, &cells);
        assert_eq!(numbers_of(&out, cells.len()), expected.to_vec(), "{formula}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }
}

/// The clock is bound to the request's reference date, and the serial depends on the workbook's
/// date system. Both systems are driven through the ABI rather than argued about.
#[test]
fn today_is_bound_to_the_reference_date_in_both_date_systems() {
    for (system, expected) in [
        (wire::DATE_SYSTEM_1900, REFERENCE_SERIAL_1900),
        (wire::DATE_SYSTEM_1904, REFERENCE_SERIAL_1904),
    ] {
        let s = Session::open(&options(), &numeric_workbook(&[(1, 1, 1.0)], system));
        let mut out = s.run((1, 1), "=TODAY()", &[(1, 1)]);
        assert_eq!(
            numbers_of(&out, 1),
            vec![expected],
            "TODAY() at 2026-09-11 under date system {system}"
        );
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }
}

/// The control for the row above, at the one instant ADR-019 §Isolation measured: 2000-01-01 in
/// the 1900 system is serial 36,526. If the engine's epoch ever moves, this fails beside the two
/// derived numbers rather than leaving them to be argued about.
#[test]
fn the_adr_measured_anchor_still_holds() {
    let s = Session::open(
        &options_at(ADR_ANCHOR_EPOCH),
        &numeric_workbook(&[(1, 1, 1.0)], wire::DATE_SYSTEM_1900),
    );
    let mut out = s.run((1, 1), "=TODAY()", &[(1, 1)]);
    assert_eq!(numbers_of(&out, 1), vec![ADR_ANCHOR_SERIAL_1900]);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// `NOW()` is the reference date at midnight, so it equals `TODAY()` exactly and has no fractional
/// part. `create` enforces the midnight itself; this is the observable consequence.
#[test]
fn now_is_the_reference_date_at_midnight() {
    let s = Session::open(&options(), &numeric_workbook(&[(1, 1, 1.0)], wire::DATE_SYSTEM_1900));
    let mut out = s.run((1, 1), "=NOW()", &[(1, 1)]);
    let now = numbers_of(&out, 1)[0];
    assert_eq!(now, REFERENCE_SERIAL_1900, "NOW() carries no time fraction");
    assert_eq!(now.fract(), 0.0);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// A reference date carrying a time of day is refused rather than rounded: a caller that sends one
/// learns so, instead of silently getting a different `NOW()` than it asked for.
#[test]
fn a_reference_date_that_is_not_midnight_is_refused_at_create() {
    unsafe {
        let o = options_at(REFERENCE_EPOCH + 1);
        let mut engine: *mut c_void = core::ptr::null_mut();
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), ERR_WIRE);
        assert!(engine.is_null(), "a refused create hands back no handle");
        assert!(
            last_error(core::ptr::null_mut()).contains("midnight"),
            "the refusal says why: {}",
            last_error(core::ptr::null_mut())
        );
    }
}

/// The analysis form REPORTS every violation in one payload — three different FS-11 §2.7 (c) rows
/// from one parse — while its STATUS refuses the rule. Both halves at once, because that pairing is
/// the contract: §5.2's per-rule refusal beside §3.3 step 3's "collected and reported together,
/// never just the first", and nothing was evaluated either way.
#[test]
fn the_analysis_form_reports_every_violation_and_refuses_in_its_status() {
    let s = Session::gantt();
    let text = format!("=IF(RAND()<0.5,INDIRECT(\"A1\"),SUM({}))", vec!["1"; 300].join(","));
    let (status, p) = s.analyse((11, 4), &text);
    assert_eq!(status, ERR_LIMIT, "a structural breach outranks the profile rows — row 8");
    assert_eq!(p.parse_status, PARSE_ACCEPTED);
    assert_eq!(p.excluded, vec!["INDIRECT", "RAND"], "both excluded families, from one parse");
    assert_eq!(p.limits, wire::LIMIT_ARGS, "and the argument-count breach beside them");
    assert_eq!(p.max_args, 300);
    assert_eq!(p.length, text.chars().count() as u32, "the measured length is reported back");
    assert_eq!(p.depth, 2, "IF's arguments are one level down, SUM's own are two");
    assert!(p.functions.contains(&"IF".to_string()));
    assert!(p.functions.contains(&"SUM".to_string()));
    assert_eq!(
        p.extent,
        reanchor::Extent::default(),
        "FS-11 §4: a refused analysis reports RelativeExtent as (0, 0, 0, 0)"
    );
    assert!(last_error(s.engine).contains("255"), "the refusal names the limit it broke");
}

/// FS-11 §4's `RelativeExtent` reaches the wire, and it is measured from the anchor the request
/// carried. §2.7 (b) gives it one consumer — (c) row 9, "decided by Rendlio from
/// `PreparedExpression.RelativeExtent` and the rule's `sqref`" — which cannot be decided at all if
/// the four numbers are not reported.
#[test]
fn the_analysis_form_reports_the_relative_extent() {
    let s = Session::gantt();
    let at_its_anchor = s.prepare((11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    assert_eq!(
        at_its_anchor.extent,
        reanchor::Extent::default(),
        "every relative part of the Gantt rule sits on its own anchor"
    );

    let from_above = s.prepare((10, 6), "=AND($B11<=D$10,D$10<=$C11)");
    assert_eq!(
        from_above.extent,
        reanchor::Extent { min_row: 1, max_row: 1, min_col: -2, max_col: -2 },
        "the same expression, measured from a different origin"
    );

    let range = s.prepare((11, 4), "=SUM(B2:E20)");
    assert_eq!(range.extent, reanchor::Extent { min_row: -9, max_row: 9, min_col: -2, max_col: 1 });
}

/// A parser rejection — FS-11 §2.7 (c) row 7 — is `ERR_REFUSED` with a payload at analysis and
/// `ERR_REFUSED` with nothing at evaluation, and it ends neither the session nor the measurement of
/// the next rule, which is the whole point of a PER-RULE refusal.
#[test]
fn a_parser_rejection_is_a_per_rule_refusal_in_both_forms() {
    let s = Session::gantt();
    let (status, bad) = s.analyse((11, 4), "=AND($B11<=D$10,");
    assert_eq!(status, ERR_REFUSED);
    assert_eq!(bad.parse_status, PARSE_REJECTED);
    assert_eq!(bad.functions, Vec::<String>::new(), "nothing was parsed, so nothing is claimed");
    assert!(last_error(s.engine).contains("parse:"), "the reason is readable");

    // The measurement of the NEXT rule still happens, which is the whole point.
    let good = s.prepare((11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    assert_eq!(good.parse_status, PARSE_ACCEPTED);
    assert_eq!(good.functions, vec!["AND"]);
    assert_ne!(good.id, bad.id, "a refused expression still took an id, and keeps it");

    let (status, message) = s.evaluate((11, 4), bad.id, &[(11, 4)]).expect_err("refused");
    assert_eq!(status, ERR_REFUSED);
    assert!(message.contains("rejected by the parser"), "{message}");
}

/// A refused expression is refused for the whole call with no values written, and the two FS rows
/// come back as two different statuses because they are two different exits.
#[test]
fn a_refused_expression_never_becomes_a_cell_value() {
    let s = Session::gantt();
    let cells: &[(u32, u32)] = &[(11, 4), (11, 5)];
    for (formula, want, why) in [
        // FS-11 §3.4's excluded-by-design list, inside an otherwise ordinary rule — §2.7 (c) row 2.
        ("=AND(RAND()<0.5,$B11<=D$10)".to_string(), ERR_REFUSED, "excluded by design"),
        // §2.7 (c) row 3: an external reference, W6101.
        ("=[1]Sheet1!A1".to_string(), ERR_REFUSED, "external reference"),
        // Row 4, the half a parse can see, and row 5.
        ("=OR(D$10={1,2})".to_string(), ERR_REFUSED, "array constant"),
        ("=SUM(Table1[Amount])".to_string(), ERR_REFUSED, "structured table reference"),
        // FS-11 §3.2's nesting maximum, inside the 65..71 band the parser accepts: row 8, W6109.
        (preflight::tests::nest(70), ERR_LIMIT, "nesting depth"),
    ] {
        // The analysis form refuses it, in its status, with the reason readable...
        let (status, p) = s.analyse((11, 4), &formula);
        assert_eq!(status, want, "analysis status for {formula}");
        let message = last_error(s.engine);
        assert!(message.contains(why), "the refusal says why: {message}");

        // ...and asking for values anyway is the same refusal with nothing written.
        let (status, message) = s.evaluate((11, 4), p.id, cells).expect_err("refused");
        assert_eq!(status, want, "evaluation status for {formula}");
        assert!(message.contains(why), "the refusal says why: {message}");
    }

    // The control: the same grid, a rule that prepares clean, still evaluates.
    let mut out = s.run((11, 4), "=AND($B11<=D$10,D$10<=$C11)", cells);
    assert!(!out.ptr.is_null());
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// Every family of FS-11 §3.4's list, one representative call each, refused through the ABI.
/// Named by family so a row that stops being refused says which one.
#[test]
fn every_excluded_family_is_refused_through_the_abi() {
    let s = Session::gantt();
    for (family, formula) in [
        ("RNG", "=RAND()"),
        ("RNG", "=RANDBETWEEN(1,10)"),
        ("environment", "=INFO(\"system\")"),
        ("environment", "=CELL(\"row\",A1)"),
        ("dynamic reference", "=INDIRECT(\"A1\")"),
        ("dynamic reference", "=OFFSET(A1,1,0)"),
        ("external data", "=WEBSERVICE(\"https://example.invalid\")"),
        ("pivot/cube", "=GETPIVOTDATA(\"Sales\",A1)"),
        ("pivot/cube", "=CUBEVALUE(\"c\",\"m\")"),
    ] {
        let (status, p) = s.analyse((11, 4), formula);
        assert_eq!(status, ERR_REFUSED, "{family}: {formula}");
        assert_eq!(p.parse_status, PARSE_ACCEPTED, "{formula}");
        assert!(!p.excluded.is_empty(), "{family}: {formula} must be named in the payload");
        let (status, message) = s.evaluate((11, 4), p.id, &[(11, 4)]).expect_err("refused");
        assert_eq!(status, ERR_REFUSED, "{family}: {formula}");
        assert!(message.contains("excluded by design"), "{family}: {message}");
    }

    // ...and the clock row, which this scope BINDS rather than refuses. Stated as a control so the
    // departure from §3.4 is asserted rather than merely written down.
    for formula in ["=TODAY()", "=NOW()"] {
        let p = s.prepare((11, 4), formula);
        assert!(p.excluded.is_empty(), "{formula} is bound to the reference date, not refused");
    }
}

/// FS-11 §3.5: "two runs over identical input bytes and options must produce bit-identical
/// values". Two whole sessions, from `create` on, compared byte for byte.
#[test]
fn two_runs_over_identical_bytes_produce_identical_values() {
    let cells: &[(u32, u32)] = &[(11, 4), (11, 5), (11, 6), (11, 7), (12, 4), (12, 5)];
    let run = || {
        let s = Session::gantt();
        let mut out = s.run((11, 4), "=AND($B11<=D$10,D$10<=$C11)", cells);
        let first = bytes_of(&out);
        unsafe { rendlio_recalc_v1_free(&mut out) };
        let mut out = s.run((11, 4), "=WEEKDAY(D$10,2)>5", cells);
        let second = bytes_of(&out);
        unsafe { rendlio_recalc_v1_free(&mut out) };
        (first, second)
    };
    assert_eq!(run(), run(), "the same bytes in, the same bytes out");
}

/// A panic inside the boundary becomes [`ERR_PANIC`] with a message, and never an abort. The guard
/// is tested directly because it IS the mechanism: every `extern "C"` body above runs inside it,
/// and a library that aborts takes the CLI down with no output and none of FS-11 §3.7's exit codes.
#[test]
fn a_panic_at_the_boundary_becomes_a_fault_rather_than_an_abort() {
    let slot: ErrorSlot = Arc::new(Mutex::new(String::new()));

    let code = guard(Some(&slot), || panic!("a deliberate panic from inside the boundary"));
    assert_eq!(code, ERR_PANIC);
    let message = slot.lock().expect("slot").clone();
    assert!(message.contains("did not abort"), "{message}");
    assert!(message.contains("a deliberate panic"), "the payload is carried out: {message}");

    // An index-out-of-bounds panic — the shape a wire-reading bug would take — carries a payload
    // of a different Rust type, and the boundary must survive that one too.
    let code = guard(Some(&slot), || {
        let v: Vec<u8> = Vec::new();
        c_int::from(v[3])
    });
    assert_eq!(code, ERR_PANIC);

    // And the control: the guard is transparent on the path that does not panic.
    assert_eq!(guard(Some(&slot), || OK), OK);
}

/// Malformed input is a wire fault with a message, never a crash and never a value. Every prefix
/// of a well-formed blob is driven through the two entry points that read one.
#[test]
fn a_malformed_blob_is_a_wire_fault_rather_than_a_crash() {
    unsafe {
        // A truncated OPTIONS blob, at every length.
        let full = options();
        for cut in 0..full.len() {
            let mut engine: *mut c_void = core::ptr::null_mut();
            let status = rendlio_recalc_v1_create(full.as_ptr(), cut, &mut engine);
            assert_eq!(status, ERR_WIRE, "a {cut}-byte options blob");
            assert!(engine.is_null());
        }

        // A truncated WORKBOOK blob, at every length.
        let o = options();
        let mut engine: *mut c_void = core::ptr::null_mut();
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);
        let blob = gantt_workbook();
        for cut in 0..blob.len() {
            let mut wb: *mut c_void = core::ptr::null_mut();
            let status = rendlio_recalc_v1_load_workbook(engine, blob.as_ptr(), cut, &mut wb);
            assert_ne!(status, OK, "a {cut}-byte workbook blob must not load");
            assert!(wb.is_null());
        }
        rendlio_recalc_v1_destroy(engine);
    }

    // A truncated FORMATTING request, at every length, in both of its forms.
    let s = Session::gantt();
    for cells in [&[][..], &[(11u32, 4u32)][..]] {
        let q =
            formatting_request(0, (11, 4), Expression::Text("=AND($B11<=D$10,D$10<=$C11)"), cells);
        for cut in 0..q.len() {
            let mut out = RBuf::empty();
            let status =
                unsafe { rendlio_recalc_v1_evaluate_formatting(s.wb, q.as_ptr(), cut, &mut out) };
            assert_eq!(status, ERR_WIRE, "a {cut}-byte request over {} cells", cells.len());
            assert!(out.ptr.is_null());
        }
    }

    // An evaluating request naming a token nothing prepared.
    let (status, message) = s.evaluate((11, 4), 99, &[(11, 4)]).expect_err("no such id");
    assert_eq!(status, ERR_ARGUMENT);
    assert!(message.contains("99"), "{message}");

    // An expression-kind byte this crate does not know is a wire fault rather than a silent
    // reading of the bytes that follow it as whichever form the reader expected.
    let mut q = formatting_request(0, (11, 4), Expression::Prepared(0), &[]);
    // magic, sheet index, anchor row, anchor column — then the expression-kind byte.
    q[16] = 9;
    let mut out = RBuf::empty();
    let status =
        unsafe { rendlio_recalc_v1_evaluate_formatting(s.wb, q.as_ptr(), q.len(), &mut out) };
    assert_eq!(status, ERR_WIRE);
    assert!(last_error(s.engine).contains("expression kind"), "{}", last_error(s.engine));
}

/// Null pointers are an argument fault on every entry point that takes one, not a segfault.
#[test]
fn a_null_handle_is_an_argument_fault() {
    unsafe {
        let mut out = RBuf::empty();
        let one = [0u8; 1];
        assert_eq!(
            rendlio_recalc_v1_create(core::ptr::null(), 0, core::ptr::null_mut()),
            ERR_ARGUMENT
        );
        assert_eq!(
            rendlio_recalc_v1_supported_functions(core::ptr::null_mut(), &mut out),
            ERR_ARGUMENT
        );
        assert_eq!(rendlio_recalc_v1_engine_info(core::ptr::null_mut(), &mut out), ERR_ARGUMENT);
        assert_eq!(
            rendlio_recalc_v1_evaluate_formatting(core::ptr::null_mut(), one.as_ptr(), 1, &mut out),
            ERR_ARGUMENT
        );
        assert_eq!(
            rendlio_recalc_v1_last_error(core::ptr::null_mut(), core::ptr::null_mut()),
            ERR_ARGUMENT
        );
        // The two destroy calls and free take null without complaint, which is what lets a C#
        // finaliser run unconditionally.
        rendlio_recalc_v1_destroy(core::ptr::null_mut());
        rendlio_recalc_v1_destroy_wb(core::ptr::null_mut());
        rendlio_recalc_v1_free(core::ptr::null_mut());
    }
}

/// The registry snapshot is byte-stable within a process — FS-11 §4 makes it the runtime source of
/// truth CI asserts the published profile against, and a source of truth that reorders itself is
/// not one. It also has to actually contain the functions this scope evaluates.
#[test]
fn supported_functions_is_stable_and_carries_this_scope_s_inventory() {
    let s = Session::gantt();
    let read = || unsafe {
        let mut out = RBuf::empty();
        assert_eq!(rendlio_recalc_v1_supported_functions(s.engine, &mut out), OK);
        let bytes = bytes_of(&out);
        rendlio_recalc_v1_free(&mut out);
        bytes
    };
    let first = read();
    assert_eq!(first, read(), "two calls in one process return identical buffers");

    let text = String::from_utf8(first).expect("utf-8");
    for name in ["AND", "OR", "IF", "SUM", "WEEKDAY", "TODAY", "ROW", "COLUMN", "MOD"] {
        assert!(
            text.lines().any(|l| l.split('\t').nth(1) == Some(name)),
            "the registry has no {name}"
        );
    }
}

/// A defined name whose text is a FORMULA is pre-evaluated once against the frozen clock and
/// registered as a literal — ADR-019 decision 4, fourth bullet, because the ad-hoc interpreter
/// path does not resolve `NamedDefinition::Formula`.
#[test]
fn a_formula_valued_defined_name_resolves_against_the_frozen_clock() {
    let mut blob = numeric_workbook(&[(1, 1, 1.0)], wire::DATE_SYSTEM_1900);
    // Replace the trailing "no defined names" word with one name, `today = TODAY()`.
    blob.truncate(blob.len() - 4);
    blob.extend_from_slice(&1u32.to_le_bytes());
    blob.extend_from_slice(&5u32.to_le_bytes());
    blob.extend_from_slice(b"today");
    blob.extend_from_slice(&wire::SCOPE_WORKBOOK.to_le_bytes());
    blob.push(1); // is a formula
    blob.extend_from_slice(&8u32.to_le_bytes());
    blob.extend_from_slice(b"=TODAY()");

    let s = Session::open(&options(), &blob);
    let mut out = s.run((1, 1), "=today", &[(1, 1)]);
    assert_eq!(numbers_of(&out, 1), vec![REFERENCE_SERIAL_1900]);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// An undefined name is named in the analysis payload and refused by both forms — FS-11 §2.7 (c)
/// row 6, §3.2 step 3's W6104. The payload is what carries the offending identifier §4's
/// `ExpressionRefusal.Subject` needs.
#[test]
fn an_undefined_name_is_flagged_and_refused() {
    let s = Session::gantt();
    let (status, p) = s.analyse((11, 4), "=SUM(SalesTotal)");
    assert_eq!(status, ERR_REFUSED);
    assert_eq!(p.flags, wire::FLAG_UNRESOLVED_NAME);
    assert_eq!(p.unresolved, vec!["SalesTotal"]);
    let (status, message) = s.evaluate((11, 4), p.id, &[(11, 4)]).expect_err("refused");
    assert_eq!(status, ERR_REFUSED);
    assert!(message.contains("SalesTotal"), "{message}");
}

/// A defined name this shim cannot turn into a `NamedDefinition` refuses **the rules that read it**
/// and nothing else — FS-11 §2.7 (c) row 6, whose refusal is of "that rule — never the conversion,
/// and never another rule".
///
/// The first five rows made `load_workbook` fail outright before the round that added them, which
/// under §2.7 (g) case 2 refuses every rule in the workbook: a page that loses all its conditional
/// formatting because one unrelated name held an array constant. RE-1461's rows below them failed
/// the other way, registered silently. Each row asserts the three things that together are the fix
/// — the workbook LOADS (`Session::open` asserts the status), an unrelated rule still evaluates,
/// and a rule reading the name is refused with the identifier in the payload.
#[test]
fn a_name_the_shim_cannot_model_refuses_its_readers_and_nothing_else() {
    for (label, is_formula, text) in [
        // `Cell3D`/`Range3D`: parsed fine, but not placement-independent, so not modellable.
        ("a 3-D name", false, "Sheet1:Sheet2!$A$1"),
        ("a multi-area name", false, "Sheet1!$A$1:$B$2,Sheet1!$D$1"),
        // The two the preflight began refusing this round, which is what widened the blast radius.
        ("an array-constant name", true, "={10,20,30}"),
        ("a structured-reference name", true, "=SUM(Table1[Amount])"),
        // An excluded family (FS-11 §3.4) reached through a name.
        ("a RAND()-valued name", true, "=RAND()"),
        // RE-1461's rows. A relative component is a different address per referencing cell
        // under one reading and the address as written under the other, and which holds is
        // FS-11 **OPEN-22** — so it is refused rather than pinned to either.
        ("a relative-row name", false, "Sheet1!$A1"),
        ("a relative-column name", false, "Sheet1!A$1"),
        ("a wholly relative name", false, "Sheet1!A1"),
        ("a range with a relative corner", false, "Sheet1!$A1:$B$2"),
        // The same question on the formula route, which is where a text FS-01 §4.6's grammar
        // rejects arrives. Each of these was evaluated once at the first sheet's A1 and registered
        // silently: the first answered C11 from every reader, the second is a Gantt duration's
        // shape and answered 2, `ROW()` answered 1 from anywhere.
        ("a formula over a relative row", true, "=Sheet1!$C11*1"),
        ("a duration between two relative rows", true, "=Sheet1!$C11-Sheet1!$B11"),
        ("a sheetless relative formula", true, "=$C11"),
        ("a sum over a range with relative rows", true, "=SUM(Sheet1!$B11:$C11)"),
        ("a sum over a relative whole column", true, "=SUM(Sheet1!C:C)"),
        ("a sum over a relative whole row", true, "=SUM(Sheet1!11:11)"),
        ("a 3-D cell with a relative row", true, "=SUM(Sheet1:Sheet1!$C11)"),
        ("a 3-D range with relative rows", true, "=SUM(Sheet1:Sheet1!$B11:$C11)"),
        // No reference at all, and the same position read: the engine's own function contracts
        // mark these two, at arity 0, as the placement-dependent ones.
        ("an argument-less ROW()", true, "=ROW()"),
        ("an argument-less COLUMN()", true, "=COLUMN()"),
        // Implicit intersection picks the operand's cell in the reader's row or column.
        ("the implicit-intersection operator", true, "=@Sheet1!$C$11:$C$12"),
        // Neither is placement-independent either, and neither may be a fatal load: the sheet a
        // name's TEXT cannot be resolved against is a name this shim cannot model, where the
        // sheet its SCOPE names is a corrupt blob and stays fatal.
        ("a name with no sheet prefix", false, "$A$1"),
        ("a name on a sheet the workbook has not", false, "Ghost!$A$1"),
    ] {
        let s = Session::open(&options(), &gantt_with_name("Thresholds", is_formula, text));

        // "Sent but not modellable" is distinguishable from "never sent".
        let note = last_error(s.engine);
        assert!(note.contains("Thresholds"), "{label}: last_error said {note:?}");
        assert!(note.contains("not modelled"), "{label}: last_error said {note:?}");

        // A rule that does NOT read the name is untouched — this is the whole point.
        let mut out = s.run((11, 4), "=AND($B11<=D$10,D$10<=$C11)", &[(11, 4)]);
        assert_eq!(kinds_of(&out, 1), vec![wire::KIND_BOOL_TRUE], "{label}");
        unsafe { rendlio_recalc_v1_free(&mut out) };

        // A rule that DOES read it is refused, by name.
        let (status, p) = s.analyse((11, 4), "=$D$10>Thresholds");
        assert_eq!(status, ERR_REFUSED, "{label}");
        assert_eq!(p.unresolved, vec!["Thresholds"], "{label}");
    }
}

/// A reference-valued defined name resolves — the regression RE-1461 is named for.
///
/// `parse_reference_text` registered every shape it accepted as `NamedDefinition::Formula`, and the
/// ad-hoc `Interpreter` path this shim evaluates on does not resolve that variant: the engine reads
/// a *computed* value off the name's vertex, and a shim that recalculates nothing never puts one
/// there. So the name passed the preflight — `name_is_defined` answered true, nothing reached
/// `unresolved_names`, no rule was refused — and then died at evaluation with `#NAME?`, which is a
/// fault where the report had already promised an answer. `Cell` and `Range` are resolved straight
/// from the sheet store by the same interpreter.
///
/// Both halves are asserted, because passing the preflight was never the defect: the name must be
/// absent from the "not modelled" note AND carry its value through evaluation.
#[test]
fn an_absolute_reference_valued_defined_name_resolves_rather_than_faulting() {
    for (label, text, formula, expected) in [
        ("a cell name", "Sheet1!$C$11", "=Thresholds", 46_098.0),
        ("a range name", "Sheet1!$B$11:$C$11", "=SUM(Thresholds)", 92_194.0),
        // The reference text is normalised with a leading `=` by the caller, so both spellings of
        // the same name reach the parser — FS-11 OPEN-20 records that normalisation.
        ("an =-prefixed cell name", "=Sheet1!$B$12", "=Thresholds", 46_099.0),
        // A range written from its far corner is the ordered rectangle, which is what FS-01 §4.6
        // and the managed grammar make of the same text. Built start-to-end as written, the
        // engine read each of these as holding no cells and answered 0, silently.
        ("a one-row range, right to left", "Sheet1!$C$11:$B$11", "=SUM(Thresholds)", 92_194.0),
        ("its rows reversed", "Sheet1!$B$12:$C$11", "=SUM(Thresholds)", 184_393.0),
        ("its columns reversed", "Sheet1!$C$11:$B$12", "=SUM(Thresholds)", 184_393.0),
        ("both axes reversed", "Sheet1!$C$12:$B$11", "=SUM(Thresholds)", 184_393.0),
    ] {
        let s = Session::open(&options(), &gantt_with_name("Thresholds", false, text));

        // It was MODELLED: it is not in load_workbook's "not modelled" note.
        let note = last_error(s.engine);
        assert!(!note.contains("Thresholds"), "{label}: last_error said {note:?}");

        // And it ANSWERS — the half that was `#NAME?` before this round.
        let (status, p) = s.analyse((11, 4), formula);
        assert_eq!(status, OK, "{label}");
        assert!(p.unresolved.is_empty(), "{label}: {:?}", p.unresolved);
        let mut out = s.run((11, 4), formula, &[(11, 4)]);
        assert_eq!(numbers_of(&out, 1), vec![expected], "{label}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }
}

/// The control for the formula route's refusal: a formula-valued name that reads no position of
/// its own is still evaluated and registered — RE-1461.
///
/// `eval_text` refuses a name's text when its value depends on the cell that reads it, and these
/// are the rows a refusal drawn too wide would also catch: an absolute reference, an open axis
/// (the row of `$C:$C`, the column of `$11:$11`, neither of which a `$` could pin), and `ROW` and
/// `COLUMN` given an argument, which read the argument and not the reader. Each is read from two
/// cells and must answer the same for both.
#[test]
fn a_formula_valued_name_that_reads_no_position_of_its_own_still_resolves() {
    for (label, text, expected) in [
        ("an absolute cell", "=Sheet1!$C$11*1", 46_098.0),
        ("an absolute whole column", "=SUM(Sheet1!$C:$C)", 92_198.0),
        ("an absolute whole row", "=SUM(Sheet1!$11:$11)", 92_194.0),
        ("ROW of an absolute cell", "=ROW(Sheet1!$C$11)", 11.0),
        ("COLUMN of an absolute cell", "=COLUMN(Sheet1!$C$11)", 3.0),
    ] {
        let s = Session::open(&options(), &gantt_with_name("Thresholds", true, text));

        let note = last_error(s.engine);
        assert!(!note.contains("Thresholds"), "{label}: last_error said {note:?}");

        let mut out = s.run((11, 4), "=Thresholds", &[(11, 4), (12, 7)]);
        assert_eq!(numbers_of(&out, 2), vec![expected, expected], "{label}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }
}

/// A sheet-scoped name the shim cannot model still SHADOWS a workbook-scoped name of the same
/// identifier: a rule on that sheet reading it is refused by name — RE-1461's refusal, under
/// FS-11 §3.2 step 3 and OPEN-5's fallback ("a resolution this document cannot justify refuses
/// the rule per §2.7 (c) row 6 rather than guessing a binding").
///
/// `load_workbook` delivers a refusal by leaving the name unregistered, and `analyse` asks
/// `has_name(name, Some(sheet))`, which falls through to the workbook scope when the sheet defines
/// nothing. So with a workbook-scoped twin present, a rule on the sheet reads a name §3.2 step 3
/// says its reference does not denote, and answers from it — no refusal and no fault, while the
/// not-modelled note says every rule that reads the name will be refused. The first two rows are
/// RE-1461's own shape in both declaration orders; the array constant is the same mechanism
/// reached by a name the preflight refuses.
///
/// The last two rows are the controls a remedy drawn too wide would red: a sheet-scoped name the
/// shim DOES model shadows its twin, and a workbook-scoped twin the shim cannot model takes nothing
/// from a sheet-scoped name it can.
#[test]
fn a_sheet_scoped_name_the_shim_cannot_model_still_shadows_its_workbook_scoped_twin() {
    let (sheet, book) = (0, wire::SCOPE_WORKBOOK);
    for (label, definitions, expected) in [
        (
            "a relative-row name, declared before its twin",
            [(sheet, false, "Sheet1!$C11"), (book, false, "Sheet1!$C$12")],
            None,
        ),
        (
            "a relative-row name, declared after its twin",
            [(book, false, "Sheet1!$C$12"), (sheet, false, "Sheet1!$C11")],
            None,
        ),
        ("over a formula-valued twin", [(sheet, false, "Sheet1!$C11"), (book, true, "=5")], None),
        (
            "a formula over a relative row",
            [(sheet, true, "=Sheet1!$C11*1"), (book, false, "Sheet1!$C$12")],
            None,
        ),
        ("an argument-less ROW()", [(sheet, true, "=ROW()"), (book, false, "Sheet1!$C$12")], None),
        ("an array-constant name", [(sheet, true, "={10,20,30}"), (book, true, "=5")], None),
        (
            "control: a sheet-scoped name the shim models",
            [(sheet, false, "Sheet1!$C$11"), (book, false, "Sheet1!$C$12")],
            Some(46_098.0),
        ),
        (
            "control: a workbook-scoped twin the shim cannot model",
            [(book, false, "Sheet1!$C11"), (sheet, false, "Sheet1!$C$12")],
            Some(46_100.0),
        ),
    ] {
        let s = Session::open(&options(), &gantt_with_scoped_name("Thresholds", &definitions));

        match expected {
            None => {
                let (status, p) = s.analyse((11, 4), "=Thresholds");
                assert_eq!(status, ERR_REFUSED, "{label}: {:?}", p.unresolved);
                assert_eq!(p.unresolved, vec!["Thresholds"], "{label}");
            }
            Some(value) => {
                let mut out = s.run((11, 4), "=Thresholds", &[(11, 4)]);
                assert_eq!(numbers_of(&out, 1), vec![value], "{label}");
                unsafe { rendlio_recalc_v1_free(&mut out) };
            }
        }
    }
}

/// A refused sheet-scoped name shadows its workbook-scoped twin in whatever case the reader writes
/// it, because the engine finds a name in any case: its key is the identifier folded by
/// `to_lowercase`, Unicode included. A shadow keyed on the name as declared would let `thresholds`
/// through to the twin, and one folded by `to_ascii_lowercase` would let `ввод` through.
///
/// Each row first reads the twin alone in the same spelling, and it answers. That is what makes
/// the refusal the shadow's: a twin that failed to register would refuse the reader by itself.
#[test]
fn a_refused_sheet_scoped_name_shadows_its_twin_in_whatever_case_it_is_read() {
    let (sheet, book) = (0, wire::SCOPE_WORKBOOK);
    for (declared, read) in
        [("Thresholds", "thresholds"), ("Thresholds", "THRESHOLDS"), ("Ввод", "ввод")]
    {
        let formula = format!("={read}");

        let twin = Session::open(
            &options(),
            &gantt_with_scoped_name(declared, &[(book, false, "Sheet1!$C$12")]),
        );
        let mut out = twin.run((11, 4), &formula, &[(11, 4)]);
        assert_eq!(numbers_of(&out, 1), vec![46_100.0], "{declared} read as {read}, alone");
        unsafe { rendlio_recalc_v1_free(&mut out) };

        let s = Session::open(
            &options(),
            &gantt_with_scoped_name(
                declared,
                &[(sheet, false, "Sheet1!$C11"), (book, false, "Sheet1!$C$12")],
            ),
        );
        let (status, p) = s.analyse((11, 4), &formula);
        assert_eq!(status, ERR_REFUSED, "{declared} read as {read}: {:?}", p.unresolved);
        assert_eq!(p.unresolved, vec![read], "{declared} read as {read}");
    }
}

/// A formula-valued name that reads a refused sheet-scoped name is refused itself, rather than
/// evaluated against that name's workbook-scoped twin. The shim evaluates a formula-valued name
/// once, from the first sheet, so this is the same shadow on the other route.
///
/// Declaration order is what three rows are about. `load_workbook` reads every name before it
/// registers any, so a formula-valued name finds a sheet-scoped name declared after it too. The
/// third row is the order a shim that noted each declaration only as it reached it would get
/// wrong: the twin already registered and the sheet-scoped name not yet reached. The fourth is
/// that order with a sheet-scoped name the shim DOES model, which is not registered yet when
/// `Limit` is evaluated, so it is refused rather than answered from the twin.
///
/// The controls: a modelled sheet-scoped name declared first is the one `Limit` reads, and with no
/// sheet-scoped name at all `Limit` reads the twin. A workbook-scoped answer is wrong only where the
/// sheet declares the name.
#[test]
fn a_formula_valued_name_that_reads_a_refused_sheet_scoped_name_is_refused() {
    let (sheet, book) = (0, wire::SCOPE_WORKBOOK);
    let refused = ("Thresholds", sheet, false, "Sheet1!$C11");
    let modelled = ("Thresholds", sheet, false, "Sheet1!$C$11");
    let twin = ("Thresholds", book, false, "Sheet1!$C$12");
    let limit = ("Limit", book, true, "=Thresholds+0");
    for (label, definitions, expected) in [
        ("declared after the name it reads", vec![refused, twin, limit], None),
        ("declared before it", vec![limit, refused, twin], None),
        ("declared between the twin and the name it reads", vec![twin, limit, refused], None),
        ("before a modelled name, after the twin", vec![twin, limit, modelled], None),
        ("control: a modelled name declared first", vec![modelled, twin, limit], Some(46_098.0)),
        ("control: no sheet-scoped name", vec![twin, limit], Some(46_100.0)),
    ] {
        let s = Session::open(&options(), &gantt_with_names(&definitions));

        match expected {
            None => {
                let note = last_error(s.engine);
                assert!(note.contains("Limit ("), "{label}: last_error said {note:?}");
                let (status, p) = s.analyse((11, 4), "=Limit");
                assert_eq!(status, ERR_REFUSED, "{label}: {:?}", p.unresolved);
                assert_eq!(p.unresolved, vec!["Limit"], "{label}");
            }
            Some(value) => {
                let mut out = s.run((11, 4), "=Limit", &[(11, 4)]);
                assert_eq!(numbers_of(&out, 1), vec![value], "{label}");
                unsafe { rendlio_recalc_v1_free(&mut out) };
            }
        }
    }
}

/// An error kind the wire has no code for is a FAULT, never a substituted value.
///
/// FS-01 §4.3 names fourteen kinds and the engine's `ExcelErrorKind` thirteen; the wire carries the
/// nine both can represent, at FS-01's own ordinals. The other five used to decode as `#N/A` — so a
/// cached `#SPILL!` became `#N/A`, and `=ISNA($A1)` over that column painted every spilled cell.
#[test]
fn an_unmapped_error_kind_is_a_wire_fault_rather_than_a_substituted_value() {
    unsafe {
        let o = options();
        let mut engine: *mut c_void = core::ptr::null_mut();
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);

        // The five FS-01 kinds with no engine counterpart, plus `Unknown` (14) and the
        // encode-only escape (255): each one a fault naming the code, not a value.
        for code in [7.0, 10.0, 11.0, 12.0, 13.0, 14.0, 255.0, 4096.0] {
            let blob = error_cell_workbook(code);
            let mut wb: *mut c_void = core::ptr::null_mut();
            let status =
                rendlio_recalc_v1_load_workbook(engine, blob.as_ptr(), blob.len(), &mut wb);
            assert_eq!(status, ERR_WIRE, "error kind {code} must not load");
            assert!(wb.is_null(), "error kind {code}");
            assert!(
                last_error(engine).contains("unknown error kind"),
                "error kind {code}: {}",
                last_error(engine)
            );
        }
        rendlio_recalc_v1_destroy(engine);
    }

    // And the two kinds the table gained this round DO round-trip, at FS-01's ordinals, which is
    // what makes the fault above a narrow gap rather than a wall.
    for (code, expected) in [(wire::ERR_SPILL, wire::ERR_SPILL), (wire::ERR_CALC, wire::ERR_CALC)] {
        let s = Session::open(&options(), &error_cell_workbook(code));
        let mut out = s.run((1, 1), "=$A$1", &[(1, 1)]);
        assert_eq!(kinds_of(&out, 1), vec![wire::KIND_ERROR], "code {code}");
        assert_eq!(numbers_of(&out, 1), vec![expected], "code {code}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }
}

/// A hostile COUNT field is a wire fault, not an allocation the allocator refuses.
///
/// `Vec::with_capacity(u32::MAX as usize)` calls `handle_alloc_error`, which **aborts** — not a
/// panic, so `guard`'s `catch_unwind` cannot see it, and the process dies with no status, no
/// `last_error` and none of FS-11 §3.7's exit codes.
///
/// This is a different input class from
/// [`a_malformed_blob_is_a_wire_fault_rather_than_a_crash`], which only ever feeds counts that a
/// well-formed blob wrote: here the blob is the right SIZE and one field lies about it.
#[test]
fn a_hostile_count_field_is_a_wire_fault_rather_than_an_abort() {
    // The offsets are derived from `numeric_workbook`'s layout for the nine-cell Gantt grid, and
    // the length assertion is the control: a change to the builder fails here rather than quietly
    // patching four bytes of something else.
    let blob = gantt_workbook();
    assert_eq!(blob.len(), 224, "the Gantt blob's layout moved; re-derive the offsets below");

    unsafe {
        let o = options();
        let mut engine: *mut c_void = core::ptr::null_mut();
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);

        for (label, at) in [
            ("sheet count", 5),
            ("cell count", 19),
            ("string-pool length", 144),
            ("name count", 220),
        ] {
            let mut hostile = blob.clone();
            hostile[at..at + 4].copy_from_slice(&u32::MAX.to_le_bytes());
            let mut wb: *mut c_void = core::ptr::null_mut();
            let status =
                rendlio_recalc_v1_load_workbook(engine, hostile.as_ptr(), hostile.len(), &mut wb);
            assert_eq!(status, ERR_WIRE, "{label} = u32::MAX must be a wire fault");
            assert!(wb.is_null(), "{label}");
        }
        rendlio_recalc_v1_destroy(engine);
    }
}

/// [`EXCLUDED`] is FS-11 §3.4's table minus the clock row, exactly — no additions, no omissions.
/// Transcribed from the FS here so a name quietly dropped from the constant is a red test.
#[test]
fn the_excluded_list_is_fs11_s34_minus_the_clock_row() {
    let mut from_the_fs: Vec<&str> = vec![
        // Clock: NOW, TODAY — bound to the reference date by this scope, see the constant's doc.
        "RAND",
        "RANDBETWEEN",
        "RANDARRAY", // RNG
        "INFO",
        "CELL", // Environment
        "INDIRECT",
        "OFFSET", // Dynamic reference
        "RTD",
        "WEBSERVICE", // External data
        "GETPIVOTDATA",
        "CUBEVALUE",
        "CUBEMEMBER",
        "CUBEMEMBERPROPERTY",
        "CUBERANKEDMEMBER",
        "CUBESET",
        "CUBESETCOUNT",
        "CUBEKPIMEMBER", // Pivot/cube
    ];
    from_the_fs.sort_unstable();
    let mut ours: Vec<&str> = EXCLUDED.to_vec();
    ours.sort_unstable();
    assert_eq!(ours, from_the_fs);
    assert_eq!(EXCLUDED.len(), 17);
    for clock in ["NOW", "TODAY"] {
        assert!(!EXCLUDED.contains(&clock), "{clock} is bound, not excluded, in this scope");
    }
}

/// Scale: a 200,000-cell values snapshot — the payload ADR-019 decision 5 measured the wire format
/// on — loads through the ABI and evaluates correctly over it.
///
/// **No wall-clock assertion, deliberately.** The spike's timing budget was measured in a
/// controlled container; a ceiling asserted here would run on whatever CI host is free and would
/// flake rather than catch anything. What this pins is the property a timing test would be a proxy
/// for: the snapshot loads at that scale at all, the values at both ends of it are the ones that
/// were written, and a rule evaluated over cells 199,999 apart still answers correctly.
#[test]
fn a_two_hundred_thousand_cell_snapshot_loads_and_evaluates() {
    const ROWS: u32 = 500;
    const COLS: u32 = 400;
    let mut cells = Vec::with_capacity((ROWS * COLS) as usize);
    for r in 1..=ROWS {
        for c in 1..=COLS {
            cells.push((r, c, f64::from(r) * 1_000.0 + f64::from(c)));
        }
    }
    assert_eq!(cells.len(), 200_000);

    let s = Session::open(&options(), &numeric_workbook(&cells, wire::DATE_SYSTEM_1900));
    let probes = [(1u32, 1u32), (250, 200), (ROWS, COLS)];
    let mut out = s.run((1, 1), "=A1*2", &probes);
    assert_eq!(
        numbers_of(&out, probes.len()),
        probes
            .iter()
            .map(|(r, c)| (f64::from(*r) * 1_000.0 + f64::from(*c)) * 2.0)
            .collect::<Vec<_>>(),
        "the re-anchored rule reads the cell it was moved onto, at both ends of the snapshot"
    );
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// One rule analysed once and evaluated in batches — FS-11 §5.2's "the ABI is crossed once for the
/// analysis and once per batch, never once per cell". Each batch answers positionally against its
/// own cell list, and the token from the one analysis serves every batch.
#[test]
fn one_analysis_serves_every_batch_and_each_answers_positionally() {
    let s = Session::gantt();
    let row11 = s.prepare((11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    let row12 = s.prepare((12, 4), "=AND($B12<=D$10,D$10<=$C12)");

    for (prepared, anchor, cells, expected) in [
        (
            &row11,
            (11u32, 4u32),
            &[(11u32, 4u32), (11, 7)][..],
            [wire::KIND_BOOL_TRUE, wire::KIND_BOOL_FALSE],
        ),
        (&row12, (12, 4), &[(12, 4), (12, 7)][..], [wire::KIND_BOOL_FALSE, wire::KIND_BOOL_TRUE]),
    ] {
        let mut out = s
            .evaluate(anchor, prepared.id, cells)
            .unwrap_or_else(|(status, m)| panic!("status {status}: {m}"));
        assert_eq!(kinds_of(&out, cells.len()), expected.to_vec(), "batch at {anchor:?}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }

    // Two batches of ONE rule, which is the shape (f)'s budget actually issues: the second batch
    // reads the same prepared parse, and the values are the same ones the single-batch call above
    // produced for those cells.
    let mut first = s.evaluate((11, 4), row11.id, &[(11, 4)]).expect("first batch");
    let mut second = s.evaluate((11, 4), row11.id, &[(11, 7)]).expect("second batch");
    assert_eq!(kinds_of(&first, 1), vec![wire::KIND_BOOL_TRUE]);
    assert_eq!(kinds_of(&second, 1), vec![wire::KIND_BOOL_FALSE]);
    unsafe {
        rendlio_recalc_v1_free(&mut first);
        rendlio_recalc_v1_free(&mut second);
    }
}

/// FS-11 §5.2 makes `engine_info` an ENGINE-level export so §2.7 (g) can tell its two cases apart,
/// and names the case that needs it: "a fault from `…_load_workbook` is case **2** … it is handed
/// an engine handle `create` has already returned, so the identity is readable and is reported".
/// So the fault comes first here and the identity is read after it.
#[test]
fn the_engine_identity_survives_a_workbook_that_never_loaded() {
    unsafe {
        let o = options();
        let mut engine: *mut c_void = core::ptr::null_mut();
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);

        // A workbook blob the reader refuses: (g) case 2, with no workbook handle to show for it.
        let mut wb: *mut c_void = core::ptr::null_mut();
        let bad = [0u8; 8];
        assert_ne!(rendlio_recalc_v1_load_workbook(engine, bad.as_ptr(), 8, &mut wb), OK);
        assert!(wb.is_null());

        let mut out = RBuf::empty();
        assert_eq!(rendlio_recalc_v1_engine_info(engine, &mut out), OK, "the identity is readable");
        let (name, version, abi) = read_engine_info(&out);
        assert_eq!(name, ENGINE_NAME);
        assert_eq!(version, ENGINE_VERSION);
        assert_eq!(abi, ABI_VERSION);
        rendlio_recalc_v1_free(&mut out);

        // Byte-stable: FS-11 §2.7 (e) makes the engine's name and version part of what "identical
        // options" means, so two reads in one process cannot differ.
        let mut again = RBuf::empty();
        assert_eq!(rendlio_recalc_v1_engine_info(engine, &mut again), OK);
        assert_eq!(read_engine_info(&again), (name, version, abi));
        rendlio_recalc_v1_free(&mut again);

        rendlio_recalc_v1_destroy(engine);
    }
}

/// The identity is a claim about the BUILD, and this is what holds it to one: `Cargo.lock` is what
/// `tools/licence-gate` attests and what CI builds `--locked` from, so it is the authority for what
/// engine is actually linked. A dependency bump that left [`ENGINE_VERSION`] behind would put a
/// false version in every compat report that names it.
#[test]
fn the_reported_engine_version_is_the_one_cargo_lock_resolved() {
    const LOCK: &str = include_str!("../Cargo.lock");
    let mut found: Vec<&str> = Vec::new();
    for block in LOCK.split("[[package]]") {
        let mut name = None;
        let mut version = None;
        for line in block.lines() {
            if let Some(v) = line.strip_prefix("name = ") {
                name = Some(v.trim().trim_matches('"'));
            }
            if let Some(v) = line.strip_prefix("version = ") {
                version = Some(v.trim().trim_matches('"'));
            }
        }
        if name == Some("formualizer-workbook") {
            found.push(version.expect("a locked package has a version"));
        }
    }
    assert_eq!(
        found,
        vec![ENGINE_VERSION],
        "Cargo.lock resolves formualizer-workbook to a version ENGINE_VERSION does not report"
    );
    assert_eq!(ABI_VERSION, 1, "the `v1` in every exported symbol");
}

/// The two arms that were a `#VALUE!` cell value until this round. Driven at the mapping rather
/// than through the engine — deliberately, and the one place in this file that departs from the
/// header's rule: provoking an evaluation fault, or an array result from an expression carrying no
/// array constant, would mean choosing a formula on a guess about what this engine does with it,
/// which is the guess CONTRIBUTING.md bans. What the FS fixes is the MAPPING, and that is what is under
/// test here; `evaluate_cells` has exactly one call site for it.
#[test]
fn a_fault_and_an_array_are_refusals_rather_than_cell_values() {
    let mut w = wire::ValueWriter::new();

    // FS-11 §5.2: "a fault from `…_evaluate_formatting` maps to §2.7 (g) case 2's per-rule refusal
    // (`EngineFault`)". It carries the engine's message and the cell, so the report can say which.
    let fault = write_value(&mut w, Err("divide by zero in AND".to_string()), "Sheet1", 11, 4)
        .expect_err("an engine fault is not a value");
    assert_eq!(fault.code, ERR_ENGINE);
    assert!(fault.message.contains("Sheet1!R11C4"), "{}", fault.message);
    assert!(fault.message.contains("divide by zero in AND"), "{}", fault.message);

    // FS-11 §2.7 (c) row 4, observed at evaluation rather than at the parse.
    let array =
        LiteralValue::Array(vec![vec![LiteralValue::Number(1.0), LiteralValue::Number(2.0)]]);
    let refused = write_value(&mut w, Ok(array), "Sheet1", 12, 7)
        .expect_err("an array result is not a value");
    assert_eq!(refused.code, ERR_REFUSED);
    assert!(refused.message.contains("array"), "{}", refused.message);
    assert!(refused.message.contains("Sheet1!R12C7"), "{}", refused.message);

    // The control: an error VALUE is the one non-number outcome that DOES reach a cell, and the
    // ordinary kinds still write. Nothing above wrote anything, so the writer holds these three.
    write_value(&mut w, Ok(LiteralValue::Number(1.5)), "Sheet1", 1, 1).expect("a number");
    write_value(&mut w, Ok(LiteralValue::Empty), "Sheet1", 1, 2).expect("an empty cell");
    write_value(
        &mut w,
        Ok(LiteralValue::Error(formualizer_common::ExcelError::new(ExcelErrorKind::Div))),
        "Sheet1",
        1,
        3,
    )
    .expect("an error value");
    let bytes = w.finish();
    let mut r = wire::Reader::new(&bytes);
    r.expect_magic(wire::MAGIC_VALUES).expect("magic");
    assert_eq!(r.u32().expect("count"), 3, "a refusal writes no value, and the three others do");
}

/// The origin is fixed at analysis (FS-11 §4 rule 2), so a request that pairs a token with a
/// different anchor is refused rather than answered against one of the two.
#[test]
fn a_prepared_expression_cannot_be_re_anchored_by_the_request() {
    let s = Session::gantt();
    let p = s.prepare((11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    let (status, out) = s.call((12, 4), Expression::Prepared(p.id), &[(12, 4)]);
    assert_eq!(status, ERR_ARGUMENT);
    assert!(out.ptr.is_null());
    let message = last_error(s.engine);
    assert!(message.contains("origin is fixed"), "{message}");
}

/// The expression field takes either spelling in either form: a token re-reports the analysis
/// without re-parsing, and a text evaluates without registering a token. Both are §5.2's one
/// request shape, `(expression, anchor, cells[])`, and neither is a second entry point.
#[test]
fn either_spelling_of_the_expression_field_serves_either_form() {
    let s = Session::gantt();
    let rule = "=AND($B11<=D$10,D$10<=$C11)";
    let first = s.prepare((11, 4), rule);

    // The analysis form, by token: the same payload, and no new id.
    let (status, mut out) = s.call((11, 4), Expression::Prepared(first.id), &[]);
    assert_eq!(status, OK);
    let again = read_prepared(&out);
    unsafe { rendlio_recalc_v1_free(&mut out) };
    assert_eq!(again.id, first.id);
    assert_eq!(again.functions, first.functions);
    assert_eq!(again.extent, first.extent);

    // The evaluating form, by text: values without a prior analysis.
    let cells: &[(u32, u32)] = &[(11, 4), (11, 7)];
    let (status, mut out) = s.call((11, 4), Expression::Text(rule), cells);
    assert_eq!(status, OK, "{}", last_error(s.engine));
    assert_eq!(kinds_of(&out, 2), vec![wire::KIND_BOOL_TRUE, wire::KIND_BOOL_FALSE]);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// The engine's typed result reaches the wire as a typed value, error kinds included — FS-11 §4's
/// `EngineValue` shape and FS-01 §4.3's error list. An error VALUE is an ordinary result, unlike a
/// refusal, and FS-04 §5.1 is entitled to read it as "this rule does not match this cell".
#[test]
fn a_cell_level_error_is_a_value_rather_than_a_fault() {
    let s = Session::open(
        &options(),
        &numeric_workbook(&[(1, 1, 0.0), (1, 2, 5.0)], wire::DATE_SYSTEM_1900),
    );
    let mut out = s.run((1, 1), "=B1/A1", &[(1, 1)]);
    assert_eq!(kinds_of(&out, 1), vec![wire::KIND_ERROR]);
    assert_eq!(numbers_of(&out, 1), vec![wire::ERR_DIV0]);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}
