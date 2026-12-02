//! The crate's own tests, driving the exported symbols the C# side will P/Invoke rather than a
//! parallel Rust path — the `rlib` half of `crate-type` exists for exactly that.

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

fn prepare_request(sheet: u32, anchor: (u32, u32), formula: &str) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_PREPARE.to_le_bytes());
    v.extend_from_slice(&sheet.to_le_bytes());
    v.extend_from_slice(&anchor.0.to_le_bytes());
    v.extend_from_slice(&anchor.1.to_le_bytes());
    v.extend_from_slice(&(formula.len() as u32).to_le_bytes());
    v.extend_from_slice(formula.as_bytes());
    v
}

fn evaluate_request(batches: &[(u32, &[(u32, u32)])]) -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_REQUEST.to_le_bytes());
    v.extend_from_slice(&(batches.len() as u32).to_le_bytes());
    for (id, cells) in batches {
        v.extend_from_slice(&id.to_le_bytes());
        v.extend_from_slice(&(cells.len() as u32).to_le_bytes());
        for (r, c) in *cells {
            v.extend_from_slice(&r.to_le_bytes());
            v.extend_from_slice(&c.to_le_bytes());
        }
    }
    v
}

// -- response readers ---------------------------------------------------------------------------

/// What `prepare_expression` answered, decoded.
#[derive(Debug)]
struct PreparedResponse {
    id: u32,
    flags: u32,
    limits: u32,
    parse_status: u32,
    length: u32,
    depth: u32,
    max_args: u32,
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
        functions,
        excluded,
        unresolved,
    }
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

    /// Prepare and assert the call itself succeeded. The FS-level verdict is in the response.
    fn prepare(&self, anchor: (u32, u32), formula: &str) -> PreparedResponse {
        let q = prepare_request(0, anchor, formula);
        let mut out = RBuf::empty();
        let status =
            unsafe { rendlio_recalc_v1_prepare_expression(self.wb, q.as_ptr(), q.len(), &mut out) };
        assert_eq!(status, OK, "prepare {formula}: {}", last_error(self.engine));
        let parsed = read_prepared(&out);
        unsafe { rendlio_recalc_v1_free(&mut out) };
        parsed
    }

    fn evaluate(&self, batches: &[(u32, &[(u32, u32)])]) -> Result<RBuf, (c_int, String)> {
        let q = evaluate_request(batches);
        let mut out = RBuf::empty();
        let status = unsafe {
            rendlio_recalc_v1_evaluate_expressions(self.wb, q.as_ptr(), q.len(), &mut out)
        };
        if status == OK {
            Ok(out)
        } else {
            assert!(out.ptr.is_null(), "a faulting call writes no values");
            assert_eq!(out.len, 0, "a faulting call writes no values");
            Err((status, last_error(self.engine)))
        }
    }

    /// Prepare one expression and evaluate it over `cells`, the ordinary happy path.
    fn run(&self, anchor: (u32, u32), formula: &str, cells: &[(u32, u32)]) -> RBuf {
        let p = self.prepare(anchor, formula);
        assert_eq!(p.parse_status, PARSE_ACCEPTED, "{formula}");
        self.evaluate(&[(p.id, cells)])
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

/// `prepare_expression` REPORTS and does not refuse, which is what lets a caller collect FS-11
/// §3.3's violations across every rule before deciding. Three different rows in one response.
#[test]
fn prepare_reports_every_violation_without_evaluating() {
    let s = Session::gantt();
    let text = format!("=IF(RAND()<0.5,INDIRECT(\"A1\"),SUM({}))", vec!["1"; 300].join(","));
    let p = s.prepare((11, 4), &text);
    assert_eq!(p.parse_status, PARSE_ACCEPTED);
    assert_eq!(p.excluded, vec!["INDIRECT", "RAND"], "both excluded families, from one parse");
    assert_eq!(p.limits, wire::LIMIT_ARGS, "and the argument-count breach beside them");
    assert_eq!(p.max_args, 300);
    assert_eq!(p.length, text.chars().count() as u32, "the measured length is reported back");
    assert_eq!(p.depth, 2, "IF's arguments are one level down, SUM's own are two");
    assert!(p.functions.contains(&"IF".to_string()));
    assert!(p.functions.contains(&"SUM".to_string()));
}

/// A parser rejection is data at prepare and a refusal at evaluate — one bad rule must not end the
/// measurement of the others.
#[test]
fn a_parser_rejection_is_reported_at_prepare_and_refused_at_evaluate() {
    let s = Session::gantt();
    let bad = s.prepare((11, 4), "=AND($B11<=D$10,");
    assert_eq!(bad.parse_status, PARSE_REJECTED);
    assert_eq!(bad.functions, Vec::<String>::new(), "nothing was parsed, so nothing is claimed");

    // The measurement of the NEXT rule still happens, which is the whole point.
    let good = s.prepare((11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    assert_eq!(good.parse_status, PARSE_ACCEPTED);
    assert_eq!(good.functions, vec!["AND"]);

    let (status, message) = s.evaluate(&[(bad.id, &[(11, 4)])]).expect_err("refused");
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
        // FS-11 §3.4's excluded-by-design list, inside an otherwise ordinary rule: exit 2.
        ("=AND(RAND()<0.5,$B11<=D$10)".to_string(), ERR_REFUSED, "excluded by design"),
        // FS-11 §3.3 step 2: an external reference, W6101, exit 2.
        ("=[1]Sheet1!A1".to_string(), ERR_REFUSED, "external reference"),
        // FS-11 §3.2's nesting maximum, inside the 65..71 band the parser accepts: W6109, exit 3.
        (preflight::tests::nest(70), ERR_LIMIT, "nesting depth"),
    ] {
        let p = s.prepare((11, 4), &formula);
        let (status, message) = s.evaluate(&[(p.id, cells)]).expect_err("refused");
        assert_eq!(status, want, "status for {formula}");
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
        let p = s.prepare((11, 4), formula);
        assert_eq!(p.parse_status, PARSE_ACCEPTED, "{formula}");
        assert!(!p.excluded.is_empty(), "{family}: {formula} must be reported at prepare");
        let (status, message) = s.evaluate(&[(p.id, &[(11, 4)])]).expect_err("refused");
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

    // A truncated PREPARE request, at every length.
    let s = Session::gantt();
    let q = prepare_request(0, (11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    for cut in 0..q.len() {
        let mut out = RBuf::empty();
        let status =
            unsafe { rendlio_recalc_v1_prepare_expression(s.wb, q.as_ptr(), cut, &mut out) };
        assert_eq!(status, ERR_WIRE, "a {cut}-byte prepare request");
        assert!(out.ptr.is_null());
    }

    // An evaluate request naming an id nothing prepared.
    let (status, message) = s.evaluate(&[(99, &[(11, 4)])]).expect_err("no such id");
    assert_eq!(status, ERR_ARGUMENT);
    assert!(message.contains("99"), "{message}");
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
        assert_eq!(
            rendlio_recalc_v1_prepare_expression(core::ptr::null_mut(), one.as_ptr(), 1, &mut out),
            ERR_ARGUMENT
        );
        assert_eq!(
            rendlio_recalc_v1_evaluate_expressions(
                core::ptr::null_mut(),
                one.as_ptr(),
                1,
                &mut out
            ),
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

/// An undefined name is flagged at prepare and refused at evaluate — FS-11 §3.2 step 3's W6104.
#[test]
fn an_undefined_name_is_flagged_and_refused() {
    let s = Session::gantt();
    let p = s.prepare((11, 4), "=SUM(SalesTotal)");
    assert_eq!(p.flags, wire::FLAG_UNRESOLVED_NAME);
    assert_eq!(p.unresolved, vec!["SalesTotal"]);
    let (status, message) = s.evaluate(&[(p.id, &[(11, 4)])]).expect_err("refused");
    assert_eq!(status, ERR_REFUSED);
    assert!(message.contains("SalesTotal"), "{message}");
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

/// One prepared expression, many batches, one call — the shape the caller actually uses, and the
/// reason the results are positional across batches rather than per batch.
#[test]
fn several_batches_answer_positionally_in_one_call() {
    let s = Session::gantt();
    let row11 = s.prepare((11, 4), "=AND($B11<=D$10,D$10<=$C11)");
    let row12 = s.prepare((12, 4), "=AND($B12<=D$10,D$10<=$C12)");
    let first: &[(u32, u32)] = &[(11, 4), (11, 7)];
    let second: &[(u32, u32)] = &[(12, 4), (12, 7)];
    let mut out = s
        .evaluate(&[(row11.id, first), (row12.id, second)])
        .unwrap_or_else(|(s, m)| panic!("status {s}: {m}"));
    assert_eq!(
        kinds_of(&out, 4),
        vec![
            wire::KIND_BOOL_TRUE,
            wire::KIND_BOOL_FALSE,
            wire::KIND_BOOL_FALSE,
            wire::KIND_BOOL_TRUE,
        ],
        "batch one's two cells, then batch two's two cells"
    );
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
