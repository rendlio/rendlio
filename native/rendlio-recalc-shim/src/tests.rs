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

/// One sheet with a text in each cell of column A, from A1 on.
fn text_workbook(texts: &[String]) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_WORKBOOK.to_le_bytes());
    v.push(wire::DATE_SYSTEM_1900);
    v.extend_from_slice(&1u32.to_le_bytes());
    v.extend_from_slice(&6u32.to_le_bytes());
    v.extend_from_slice(b"Sheet1");
    v.extend_from_slice(&(texts.len() as u32).to_le_bytes());
    v.extend(core::iter::repeat_n(wire::KIND_TEXT, texts.len()));
    v.extend(core::iter::repeat_n(0f64.to_le_bytes(), texts.len()).flatten());
    let mut pool = String::new();
    for text in texts {
        v.extend_from_slice(&(pool.len() as u32).to_le_bytes());
        pool.push_str(text);
    }
    v.extend_from_slice(&(pool.len() as u32).to_le_bytes()); // where the last one ends
    v.extend_from_slice(&(pool.len() as u32).to_le_bytes());
    v.extend_from_slice(pool.as_bytes());
    for row in 1..=texts.len() as u32 {
        v.extend_from_slice(&row.to_le_bytes());
        v.extend_from_slice(&1u32.to_le_bytes());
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

/// The Gantt grid plus any defined names, in the order given — `(name, scope, text)`, the scope a
/// sheet index or `wire::SCOPE_WORKBOOK`.
fn gantt_with_names(definitions: &[(&str, u32, &str)]) -> Vec<u8> {
    let mut v = gantt_workbook();
    v.truncate(v.len() - 4); // the trailing "no defined names" word
    v.extend_from_slice(&(definitions.len() as u32).to_le_bytes());
    for (name, scope, text) in definitions {
        v.extend_from_slice(&(name.len() as u32).to_le_bytes());
        v.extend_from_slice(name.as_bytes());
        v.extend_from_slice(&scope.to_le_bytes());
        v.extend_from_slice(&(text.len() as u32).to_le_bytes());
        v.extend_from_slice(text.as_bytes());
    }
    v
}

/// The Gantt grid and one workbook-scoped name.
fn gantt_with_name(name: &str, text: &str) -> Vec<u8> {
    gantt_with_names(&[(name, wire::SCOPE_WORKBOOK, text)])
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
    unsupported: Vec<String>,
    calls: Vec<String>,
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
    let unsupported = strings(&mut r);
    let calls = strings(&mut r);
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
        unsupported,
        calls,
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
    assert!(!text.contains(corrections::PREFIX), "what the shim adds is not a workbook's to call");
}

/// A defined name is read from the evaluated cell: `today = TODAY()` is the frozen clock, a relative
/// reference counts from A1, `ROW()` is the reader's row. The rows a Gantt draws its bars with.
#[test]
fn a_defined_name_is_read_from_the_evaluated_cell() {
    let book = wire::SCOPE_WORKBOOK;
    let s = Session::open(
        &options(),
        &gantt_with_names(&[
            ("today", book, "TODAY()"),
            ("start", book, "Sheet1!$B1"),
            ("end", book, "Sheet1!$C1"),
            ("day", book, "Sheet1!A$10"),
            ("bar", book, "AND(day>=start,day<=end)"),
            ("duration", book, "end-start+1"),
            ("here", book, "ROW()"),
            ("grid", book, "Sheet1!$B$11:$C$12"),
            ("backwards", book, "Sheet1!$C$12:$B$11"),
            ("column", book, "Sheet1!$C:$C"),
        ]),
    );
    let cells = [(11, 4), (12, 7)];
    for (formula, expected) in [
        ("today", [REFERENCE_SERIAL_1900, REFERENCE_SERIAL_1900]),
        ("start", [46_096.0, 46_099.0]),
        ("day", [46_096.0, 46_099.0]),
        ("DURATION*1", [3.0, 2.0]),
        ("here", [11.0, 12.0]),
        ("SUM(grid)", [184_393.0, 184_393.0]),
        ("SUM(backwards)", [184_393.0, 184_393.0]),
        // Over a name `INDEX` answered `#REF!` while the name was the engine's to resolve.
        ("INDEX(grid,2,2)", [46_100.0, 46_100.0]),
        ("SUM(column)", [92_198.0, 92_198.0]),
        ("COUNTIF(column,$C11)", [1.0, 1.0]),
    ] {
        let mut out = s.run((11, 4), formula, &cells);
        assert_eq!(numbers_of(&out, 2), expected, "{formula}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }

    // The bars themselves: task 1 is days 1 to 3, task 2 days 4 and 5.
    let row = |r: u32| (4..9).map(move |c| (r, c));
    let cells: Vec<_> = row(11).chain(row(12)).collect();
    let mut out = s.run((11, 4), "bar", &cells);
    let (yes, no) = (wire::KIND_BOOL_TRUE, wire::KIND_BOOL_FALSE);
    assert_eq!(kinds_of(&out, 10), [yes, yes, yes, no, no, no, no, no, yes, yes]);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// What a name calls is the rule's own: an uncertified function in it reaches the function list the
/// published profile is compared with, and an excluded one refuses the rule by its name.
#[test]
fn the_functions_of_a_name_are_the_rules() {
    let s = Session::open(&options(), &gantt_with_name("Thresholds", "LOG(100)"));
    assert_eq!(s.prepare((11, 4), "MAX(1,Thresholds)").functions, ["LOG", "MAX"]);

    let s = Session::open(&options(), &gantt_with_name("Thresholds", "RAND()"));
    let (status, p) = s.analyse((11, 4), "$D$10>Thresholds");
    assert_eq!((status, p.excluded), (ERR_REFUSED, vec!["RAND".to_string()]));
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

/// A defined name that cannot take its place in a rule refuses **the rules that read it** and
/// nothing else — FS-11 §2.7 (c) row 6, whose refusal is of "that rule — never the conversion, and
/// never another rule". `crate::names` has the shapes one by one.
#[test]
fn a_name_that_cannot_be_read_refuses_its_readers_and_nothing_else() {
    for text in ["{10,20,30}", "SUM(Table1[Amount])", "[1]Sheet1!$A$1", "$C$11", "Thresholds+1"] {
        let s = Session::open(&options(), &gantt_with_name("Thresholds", text));

        let mut out = s.run((11, 4), "=AND($B11<=D$10,D$10<=$C11)", &[(11, 4)]);
        assert_eq!(kinds_of(&out, 1), vec![wire::KIND_BOOL_TRUE], "{text}");
        unsafe { rendlio_recalc_v1_free(&mut out) };

        let (status, p) = s.analyse((11, 4), "=$D$10>Thresholds");
        assert_eq!(status, ERR_REFUSED, "{text}");
        assert_eq!(p.unresolved, vec!["Thresholds"], "{text}");
        let why = last_error(s.engine);
        assert!(why.contains("Thresholds cannot be read"), "{text}: {why}");
    }
}

/// A sheet's own name hides the workbook's in a rule on that sheet, in whatever case it is written
/// (`Ввод` as well), in either order of declaration, and also where it cannot be read. In the text
/// of another name the workbook's is meant.
#[test]
fn a_sheets_own_name_hides_the_workbooks_from_its_rules() {
    let (sheet, book) = (0, wire::SCOPE_WORKBOOK);
    for (own, read) in [("Thresholds", "THRESHOLDS"), ("Ввод", "ввод")] {
        let twin = (own, book, "Sheet1!$C$12");
        let limit = ("Limit", book, twin.0);
        for (label, names, rule, by_name) in [
            ("its own", vec![(own, sheet, "Sheet1!$C$11"), twin], Some(46_098.0), 46_100.0),
            ("declared after", vec![twin, (own, sheet, "Sheet1!$C$11")], Some(46_098.0), 46_100.0),
            ("unreadable", vec![(own, sheet, "{1,2}"), twin], None, 46_100.0),
            ("only the workbook's", vec![twin], Some(46_100.0), 46_100.0),
        ] {
            let names: Vec<_> = names.into_iter().chain([limit]).collect();
            let s = Session::open(&options(), &gantt_with_names(&names));
            let (status, p) = s.analyse((11, 4), read);
            match rule {
                None => assert_eq!((status, p.unresolved), (ERR_REFUSED, vec![read.to_string()])),
                Some(value) => {
                    let mut out = s.run((11, 4), read, &[(11, 4)]);
                    assert_eq!(numbers_of(&out, 1), [value], "{own}, {label}");
                    unsafe { rendlio_recalc_v1_free(&mut out) };
                }
            }
            let mut out = s.run((11, 4), "Limit", &[(11, 4)]);
            assert_eq!(numbers_of(&out, 1), [by_name], "{own}, {label}, through a name");
            unsafe { rendlio_recalc_v1_free(&mut out) };
        }
    }
}

/// A `cfRule` stores its formula without the `=`, and it is a formula all the same. FS-11 §3.2's
/// length is the length of what the file holds.
#[test]
fn a_formula_without_its_sign_is_a_formula_and_as_long_as_it_is_written() {
    let s = Session::gantt();
    assert_eq!(s.prepare((11, 4), "WEEKDAY(D$10,2)>5").functions, ["WEEKDAY"]);

    let of_length = |n: usize| format!("$B11=\"{}\"", "a".repeat(n - 7));
    for (length, expected) in [(8_192, OK), (8_193, ERR_LIMIT)] {
        let text = of_length(length);
        assert_eq!(text.chars().count(), length);
        let (status, p) = s.analyse((11, 4), &text);
        assert_eq!((status, p.length as usize), (expected, length));
    }
}

/// What every call is given reaches the wire, and what cannot be asked is refused in words.
#[test]
fn the_analysis_form_says_what_every_call_is_given() {
    let s = Session::gantt();
    let p = s.prepare((11, 4), "SUM(LEN($B$11:$C$12))>COUNTIF($B:$B,\">0\")");
    assert_eq!(p.calls, ["SUM\tvalues", "LEN\tcells", "COUNTIF\tline\t=\">0\""]);

    let (status, p) = s.analyse((11, 4), "SUM(LEN($B:$B))");
    assert_eq!((status, p.flags), (ERR_REFUSED, wire::FLAG_UNSUPPORTED));
    assert_eq!(p.unsupported, ["reading a result of unknown size cell by cell"]);
}

/// A question whose answer depends on the values is refused when they come up, with no value for
/// any cell, and where a branch is not taken it is not asked.
#[test]
fn a_question_without_an_answer_ends_the_rule() {
    let s = Session::gantt();
    let p = s.prepare((11, 4), "(0-$B11)^0.5");
    let (status, message) = s.evaluate((11, 4), p.id, &[(11, 4)]).expect_err("no answer");
    assert_eq!(status, ERR_REFUSED);
    assert_eq!(message, "a root of a negative number (Sheet1!D11)");

    let mut out = s.run((11, 4), "IF($B11>0,1,(0-$B11)^0.5)", &[(11, 4), (12, 4)]);
    assert_eq!(numbers_of(&out, 2), [1.0, 1.0]);
    unsafe { rendlio_recalc_v1_free(&mut out) };
}

/// FS-11 §3.2 allows 64 levels, and the engine plans a tree anew at every one of them.
#[test]
fn a_formula_as_deep_as_allowed_is_answered() {
    let s = Session::gantt();
    let deep = (0..63).fold("1".to_string(), |inner, i| format!("IF($B11>{i},{inner},0)"));
    let mut out = s.run((11, 4), &deep, &[(11, 4), (13, 4)]);
    assert_eq!(numbers_of(&out, 2), [1.0, 0.0]);
    unsafe { rendlio_recalc_v1_free(&mut out) };

    // The correction of each of these reads an argument twice, and twice of twice is not done.
    for (open, close) in
        [("DAY(", ")"), ("EOMONTH(", ",0)"), ("NETWORKDAYS(1,", ")"), ("2^(0*", ")")]
    {
        let deep = format!("{}$B11{}", open.repeat(20), close.repeat(20));
        let mut out = s.run((11, 4), &deep, &[(11, 4)]);
        assert_eq!(kinds_of(&out, 1), [wire::KIND_NUMBER], "{open}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }
}

/// Every cell error of FS-01 §4.3 loads, and a rule reads it as the error it is. The engine has no
/// name for six of them; those come back as "an error" and are not `#N/A`, which is what they once
/// decoded as, so that `=ISNA($A1)` painted every spilled cell. A code that is no ordinal is a
/// corrupt blob: compared as it came, because a cast would make `-1` or NaN a `#NULL!`.
#[test]
fn every_cell_error_is_an_error_and_a_code_that_is_none_is_a_fault() {
    for code in 0..15 {
        let code = f64::from(code);
        let s = Session::open(&options(), &error_cell_workbook(code));
        let back = if wire::ERR_WITHOUT_A_KIND.contains(&code) { wire::ERR_NAMELESS } else { code };
        for (formula, kind, number) in [
            ("$A$1", wire::KIND_ERROR, back),
            ("$A$1&\"x\"", wire::KIND_ERROR, back),
            ("ISERROR($A$1)", wire::KIND_BOOL_TRUE, 0.0),
            ("IFERROR($A$1,5)", wire::KIND_NUMBER, 5.0),
        ] {
            let mut out = s.run((1, 1), formula, &[(1, 1)]);
            assert_eq!(kinds_of(&out, 1), [kind], "{code}: {formula}");
            if kind != wire::KIND_BOOL_TRUE {
                assert_eq!(numbers_of(&out, 1), [number], "{code}: {formula}");
            }
            unsafe { rendlio_recalc_v1_free(&mut out) };
        }
        let mut out = s.run((1, 1), "ISNA($A$1)", &[(1, 1)]);
        assert_eq!(kinds_of(&out, 1) == [wire::KIND_BOOL_TRUE], code == wire::ERR_NA, "{code}");
        unsafe { rendlio_recalc_v1_free(&mut out) };
    }

    let o = options();
    let mut engine: *mut c_void = core::ptr::null_mut();
    unsafe {
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);
        for code in [-1.0, 6.5, f64::NAN, 15.0, 255.0, 4096.0] {
            let blob = error_cell_workbook(code);
            let mut wb: *mut c_void = core::ptr::null_mut();
            let status =
                rendlio_recalc_v1_load_workbook(engine, blob.as_ptr(), blob.len(), &mut wb);
            assert_eq!(status, ERR_WIRE, "error kind {code} must not load");
            assert!(wb.is_null(), "error kind {code}");
            assert!(last_error(engine).contains("unknown error kind"), "error kind {code}");
        }
        rendlio_recalc_v1_destroy(engine);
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

/// What `text` answers at A1, a number.
fn number_at_a1(s: &Session, text: &str) -> f64 {
    let mut out = s.run((1, 1), text, &[(1, 1)]);
    let answer = numbers_of(&out, 1)[0];
    unsafe { rendlio_recalc_v1_free(&mut out) };
    answer
}

/// Of several values a rule takes the top-left one, as Excel does. An operator over ranges of two sizes
/// says `#N/A` where one of them ends, and `SUMPRODUCT` says `#VALUE!`.
#[test]
fn several_values_at_once() {
    let cells: Vec<_> =
        (1..=4).flat_map(|r| [(r, 1, f64::from(r)), (r, 2, f64::from(10 * r))]).collect();
    let s = Session::open(&options(), &numeric_workbook(&cells, wire::DATE_SYSTEM_1900));
    for (text, expected) in [
        ("$A$2:$B$4", 2.0),
        ("INDEX($A$1:$B$4,0,2)", 10.0),
        ("SUM($A$1:$A$4*$B$1:$B$4)", 300.0),
        ("COUNT($A$1:$A$2*$B$1:$B$4)", 2.0),
        ("SUM($A$1:$A$2*$A$1:$B$1)", 33.0),
        ("MAX(IF($A$1:$A$4<3,$B$1:$B$4))", 20.0),
        ("SUM(IF($A$1:$A$4<3,IF($B$1:$B$4>10,$B$1:$B$4),1))", 22.0),
        ("SUMPRODUCT(--($A$1:$A$4>1),$B$1:$B$4)", 90.0),
        ("SUMPRODUCT($A:$A,$B:$B)", 300.0),
        ("IFERROR(SUMPRODUCT($A$1:$A$4,$B$1),-1)", -1.0),
        ("IFERROR(SUMPRODUCT($A$1:$A$4*1,$B$1:$B$3),-1)", -1.0),
        ("IFERROR(MATCH(20,$A$1:$B$4*1,0),-1)", -1.0),
        ("IFERROR(MATCH(20,$B$2+0,0),-1)", -1.0),
        ("ROW($3:$3)", 3.0),
    ] {
        assert_eq!(number_at_a1(&s, text), expected, "{text}");
    }
}

/// `COUNTIF` over the largest number there is came to no end. The dates and texts of a column are read
/// through the same search.
#[test]
fn the_largest_number_is_counted() {
    let cells = [(1, 1, f64::MAX), (2, 1, f64::MIN), (3, 1, 1.0), (4, 1, f64::MAX)];
    let s = Session::open(&options(), &numeric_workbook(&cells, wire::DATE_SYSTEM_1900));
    for (text, expected) in [
        ("COUNTIF($A$1:$A$4,$A1)", 2.0),
        ("COUNTIF($A$1:$A$4,$A$2)", 1.0),
        ("SUMIF($A$1:$A$4,\"<>\"&$A$2,$A$3:$A$6)", f64::MAX),
    ] {
        assert_eq!(number_at_a1(&s, text), expected, "{text}");
    }
}

/// Once the rules of a workbook were as much work as they may be, a rule that reads much is refused by
/// name, and one that does not is answered all the same.
#[test]
fn a_rule_that_is_too_much_work_is_refused_and_the_others_are_not() {
    let cells: Vec<_> = (1..=900).map(|r| (r, 1, f64::from(r))).collect();
    let s = Session::open(&options(), &numeric_workbook(&cells, wire::DATE_SYSTEM_1900));
    let handle = unsafe { &*(s.wb as *mut WorkbookHandle) };
    handle.spent.store(evaluate::MOST, std::sync::atomic::Ordering::Relaxed);
    assert_eq!(number_at_a1(&s, "WEEKDAY($A1+1)"), 2.0);
    assert_eq!(number_at_a1(&s, "SUMPRODUCT(--($A$1:$A$900=$A1))"), 1.0);

    let many: Vec<(u32, u32)> = (1..=20_000).map(|r| (r, 5)).collect();
    let rule = Expression::Text("SUMPRODUCT(--($A$1:$A$900=$A1))>1");
    let (status, _) = s.call((1, 5), rule, &many);
    assert_eq!(status, ERR_REFUSED);
    assert!(
        last_error(s.engine).starts_with("more cells to read than"),
        "{}",
        last_error(s.engine)
    );
}

/// A pattern goes through a text character by character, so that over long texts the limit comes sooner.
/// What only looks at the ends of a text, or finds its text at once, is no more work there.
#[test]
fn a_pattern_over_long_texts_is_more_work_than_over_short_ones() {
    let status = |length: usize, rule: &str| {
        let s = Session::open(&options(), &text_workbook(&vec!["x".repeat(length); 100]));
        let id = s.prepare((1, 2), rule).id;
        let handle = unsafe { &*(s.wb as *mut WorkbookHandle) };
        // What is left is enough to look at the hundred cells ten times.
        let leave = |spent: &AtomicU64, most| {
            spent.store(most - 5_000, std::sync::atomic::Ordering::Relaxed);
        };
        leave(&handle.prepared.lock().expect("the table")[id as usize].spent, evaluate::LEAST);
        leave(&handle.spent, evaluate::MOST);
        match s.evaluate((1, 2), id, &[(1, 2)]) {
            Ok(mut out) => {
                unsafe { rendlio_recalc_v1_free(&mut out) };
                OK
            }
            Err((status, why)) => {
                assert!(why.starts_with("more cells to read than"), "{rule}: {why}");
                status
            }
        }
    };
    for rule in [
        "COUNTIF($A$1:$A$100,\"*\"&$C1&\"y*\")",
        "COUNTIF($A$1:$A$100,\"<>*\"&$C1&\"y*\")",
        "SUMIF($A$1:$A$100,\"?*\"&$C1&\"y*\",$D$1:$D$100)",
        "MATCH(\"*\"&$C1&\"y*\",$A$1:$A$100,0)",
    ] {
        assert_eq!(status(60, rule), OK, "{rule}");
        assert_eq!(status(6_400, rule), ERR_REFUSED, "{rule}");
    }
    for rule in [
        "COUNTIF($A$1:$A$100,\">\"&$C1&\"y\")",
        "COUNTIF($A$1:$A$100,$C1&\"x*\")",
        "SUMIF($A$1:$A$100,\"?\"&$C1&\"*y\",$D$1:$D$100)",
        "MATCH(\"*\"&$C1&\"x*\",$A$1:$A$100,0)",
    ] {
        assert_eq!(status(6_400, rule), OK, "{rule}");
    }
}

/// The limit ends a formula in the middle of a cell. A pattern is counted after its pass over the texts,
/// so that the one that went too far is done, and none of the others is begun.
#[test]
fn past_the_limit_no_other_pattern_goes_through_the_texts() {
    use std::sync::atomic::Ordering::Relaxed;
    // A hundred texts, and under them a hundred patterns.
    let texts = [vec!["x".repeat(480); 100], vec!["*y*".to_string(); 100]].concat();
    let s = Session::open(&options(), &text_workbook(&texts));
    let id = s.prepare((1, 2), "SUMPRODUCT(COUNTIF($A$1:$A$100,$A101:$A200))").id;
    let handle = unsafe { &*(s.wb as *mut WorkbookHandle) };
    // A hundred texts at 500 characters each, and 5 for every hundred characters.
    let pass = 2_500;
    let leave = |spent: &AtomicU64, most| spent.store(most - 6 * pass, Relaxed);
    leave(&handle.prepared.lock().expect("the table")[id as usize].spent, evaluate::LEAST);
    leave(&handle.spent, evaluate::MOST);
    let (status, why) = s.evaluate((1, 2), id, &[(1, 2)]).expect_err("it is refused");
    assert_eq!(status, ERR_REFUSED, "{why}");
    let too_much = handle.spent.load(Relaxed) - evaluate::MOST;
    assert!((1..=pass).contains(&too_much), "{too_much}");
}

/// A single cell far down or far across a sheet costs a rule over the whole sheet no more than what it
/// holds. The engine went over every empty cell before it, column by column to the last one there is: it
/// took gigabytes and came to no end. Where that is still what a question comes to, the rule is refused.
#[test]
fn a_far_cell_does_not_make_a_rule_read_the_empty_cells_before_it() {
    let near = [(1, 1, 4.0), (2, 1, 2.0), (3, 1, 8.0)];
    let with = |far| {
        let cells: Vec<_> = near.into_iter().chain([far]).collect();
        Session::open(&options(), &numeric_workbook(&cells, wire::DATE_SYSTEM_1900))
    };
    let s = with((1_048_576, 5, 16.0));
    for (text, expected) in [
        ("MAX($A$1:$XFD$1048576)", 16.0),
        ("MIN($A:$XFD)", 2.0),
        ("COUNT($1:$1048576)", 4.0),
        ("COUNTA($A:$XFD)", 4.0),
        ("MEDIAN($A:$XFD)", 6.0),
        ("LARGE($A:$XFD,2)", 8.0),
        ("SMALL($A:$XFD,2)", 4.0),
        ("SUMPRODUCT($A:$XFD)", 30.0),
        ("COUNTBLANK($A:$XFD)", 17_179_869_180.0),
        ("COUNTBLANK($B$1:$C$9)", 18.0),
        ("ROWS($A:$XFD)", 1_048_576.0),
    ] {
        assert_eq!(number_at_a1(&s, text), expected, "{text}");
    }

    let corner = (1_048_576, 16_384, 16.0);
    let s = with(corner);
    assert_eq!(number_at_a1(&s, "SUM($A:$XFD)"), 30.0);
    assert_eq!(number_at_a1(&s, "COUNTBLANK($A:$XFD)"), 17_179_869_180.0);
    assert_eq!(number_at_a1(&s, "MAX($A$1:$XFD$9)"), 8.0);
    assert_eq!(number_at_a1(&s, "MAX($A:$XFD)"), 16.0);
    for (far, text) in [(corner, "COUNT($A:$XFD)"), ((1_048_576, 11, 16.0), "SUMPRODUCT($A:$XFD)")]
    {
        let s = with(far);
        let (status, _) = s.call((1, 1), Expression::Text(text), &[(1, 1)]);
        assert_eq!(status, ERR_REFUSED, "{text}");
        let said = last_error(s.engine);
        assert!(said.starts_with("more cells to read than"), "{said}");
    }
}

/// An error value is a value, and a kind that the engine's value model has and this wire does not is a
/// fault that names the cell.
#[test]
fn a_kind_the_wire_does_not_have_is_a_fault() {
    let mut w = wire::ValueWriter::new();
    let error = LiteralValue::Error(ExcelError::new(ExcelErrorKind::Div));
    write_value(&mut w, error, "Sheet1", 1, 3).expect("an error value");
    let fault = write_value(&mut w, LiteralValue::Pending, "Sheet1", 11, 4)
        .expect_err("not a value of this scope");
    assert_eq!(fault.code, ERR_ENGINE);
    assert!(fault.message.contains("Sheet1!D11"), "{}", fault.message);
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

/// What [`ready`] says is what the engine keeps, and one stray value does not make it keep the rows and
/// columns before it.
#[test]
fn a_stray_value_takes_a_piece_of_rows_and_not_the_sheet() {
    let beside = |rows: u32, stray: (u32, u32)| {
        let list = (1..=rows).flat_map(|row| (1..=3).map(move |col| (row, col)));
        let mut places: Vec<(u32, u32)> = list.chain([stray]).collect();
        places.sort_unstable();
        places
    };
    let piece = u64::from(PIECE);
    for (what, places, most) in [
        ("at the end of a row of a list", beside(5_000, (4_000, 16_384)), 4 * piece),
        ("below a short list", beside(50, (1_048_576, 16_384)), 4 * piece),
        ("beside a list, an ordinary sheet", beside(5_000, (4_000, 4)), 4 * 5_000),
        ("alone in the last cell", vec![(1_048_576, 16_384)], piece),
    ] {
        let mut wb = Workbook::new_with_config(WorkbookConfig::interactive());
        wb.add_sheet("S").unwrap();
        let said = ready(&mut wb, "S", &places);
        assert!(said <= most, "{what}: {said} cells");
        for &(row, col) in &places {
            wb.set_value("S", row, col, LiteralValue::Boolean(true)).unwrap();
        }
        let sheet = wb.engine().sheet_store().sheet("S").unwrap();
        let pieces =
            sheet.columns.iter().flat_map(|c| c.chunks.iter().chain(c.sparse_chunks.values()));
        let kept: usize = pieces.map(|piece| piece.type_tag.len()).sum();
        // The two more are where the sheet was given its first and its last row.
        assert!(kept as u64 <= said + 2 * piece, "{what}: {kept} cells kept, {said} said");
    }
}

/// Values too far from each other are refused before the engine keeps a piece of rows for each, and all
/// sheets count together.
#[test]
fn values_too_far_apart_are_refused_and_not_kept() {
    let far = |values: u32| -> Vec<u8> {
        let at = |i| (1 + i / 50 * PIECE, 1 + i % 50, 1.0);
        numeric_workbook(&(0..values).map(at).collect::<Vec<_>>(), wire::DATE_SYSTEM_1900)
    };
    let twice = |one: &[u8]| -> Vec<u8> {
        // The magic and the date system, how many sheets, the sheet, no defined names.
        let sheet = &one[9..one.len() - 4];
        [&one[..5], &2u32.to_le_bytes(), sheet, sheet, &0u32.to_le_bytes()].concat()
    };
    let o = options();
    let mut engine: *mut c_void = core::ptr::null_mut();
    unsafe {
        assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);
        for (blob, expected) in
            [(far(400), OK), (far(1_600), ERR_LIMIT), (far(850), OK), (twice(&far(850)), ERR_LIMIT)]
        {
            let mut wb: *mut c_void = core::ptr::null_mut();
            let status =
                rendlio_recalc_v1_load_workbook(engine, blob.as_ptr(), blob.len(), &mut wb);
            assert_eq!(status, expected, "{} bytes: {}", blob.len(), last_error(engine));
            if expected == OK {
                rendlio_recalc_v1_destroy_wb(wb);
            } else {
                assert!(last_error(engine).contains("too far apart"), "{}", last_error(engine));
            }
        }
        rendlio_recalc_v1_destroy(engine);
    }
}
