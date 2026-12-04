//! The function registry, measured in a process that has done nothing else.
//!
//! **Why this is a file under `tests/` rather than one more `#[test]` in `src/tests.rs`.** Every
//! unit test in this crate shares one process with every other, and almost all of them open a
//! `Session`, whose first act is to load a workbook. Loading a workbook constructs
//! `formualizer_eval::engine::Engine`, which is what registers the builtins into the
//! process-global registry — so a unit test for "the FIRST call in a process sees the whole
//! registry" would measure whatever happened to run before it, and would pass with the property
//! broken. Cargo builds each file under `tests/` as its own binary and runs it in its own process,
//! which is the only isolation it offers and exactly the one this property needs. Keep this file
//! to the one test: a second one that loaded a workbook first would put the masking back.
//!
//! What it is written against (RE-1184): `rendlio_recalc_v1_supported_functions` answered a fresh
//! engine with an EMPTY buffer, and FS-11 §4 has the managed adapter query this once at startup
//! and cache it — so the emptiness was not a transient but the engine's answer for the life of the
//! handle, and the managed lane's superset assertion passed only because its siblings ran first.

use std::os::raw::c_void;

use rendlio_recalc_shim::{
    rendlio_recalc_v1_create, rendlio_recalc_v1_destroy, rendlio_recalc_v1_destroy_wb,
    rendlio_recalc_v1_free, rendlio_recalc_v1_load_workbook, rendlio_recalc_v1_supported_functions,
    wire, RBuf, OK,
};

/// 2026-09-11T00:00:00Z, the instant `src/tests.rs` freezes the clock at. Any exact UTC midnight
/// would do — `create` requires one — and this one keeps the two files reading alike.
const REFERENCE_EPOCH: i64 = 1_789_084_800;

fn options() -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_OPTIONS.to_le_bytes());
    v.extend_from_slice(&REFERENCE_EPOCH.to_le_bytes());
    v.extend_from_slice(&3u32.to_le_bytes());
    v.extend_from_slice(b"UTC");
    v.extend_from_slice(&0u64.to_le_bytes());
    v
}

/// One sheet, one numeric cell — the smallest blob `load_workbook` accepts, because what is
/// wanted here is the engine construction it performs and not the grid.
fn one_cell_workbook() -> Vec<u8> {
    let mut v = Vec::new();
    v.extend_from_slice(&wire::MAGIC_WORKBOOK.to_le_bytes());
    v.push(wire::DATE_SYSTEM_1900);
    v.extend_from_slice(&1u32.to_le_bytes());
    v.extend_from_slice(&6u32.to_le_bytes());
    v.extend_from_slice(b"Sheet1");
    v.extend_from_slice(&1u32.to_le_bytes());
    v.push(wire::KIND_NUMBER);
    v.extend_from_slice(&1.0f64.to_le_bytes());
    v.extend_from_slice(&0u32.to_le_bytes());
    v.extend_from_slice(&0u32.to_le_bytes());
    v.extend_from_slice(&0u32.to_le_bytes()); // empty string pool
    v.extend_from_slice(&1u32.to_le_bytes()); // row 1
    v.extend_from_slice(&1u32.to_le_bytes()); // column 1
    v.extend_from_slice(&0u32.to_le_bytes()); // no defined names
    v
}

fn registry(engine: *mut c_void) -> String {
    unsafe {
        let mut out = RBuf::empty();
        assert_eq!(rendlio_recalc_v1_supported_functions(engine, &mut out), OK);
        let bytes = core::slice::from_raw_parts(out.ptr, out.len).to_vec();
        rendlio_recalc_v1_free(&mut out);
        String::from_utf8(bytes).expect("the registry is UTF-8")
    }
}

#[test]
fn the_first_call_in_a_process_answers_with_the_whole_registry() {
    unsafe {
        let opts = options();
        let mut engine: *mut c_void = core::ptr::null_mut();
        assert_eq!(rendlio_recalc_v1_create(opts.as_ptr(), opts.len(), &mut engine), OK, "create");

        // NOTHING in this process has loaded a workbook, which is the whole point of the file.
        let cold = registry(engine);
        let names: Vec<&str> = cold.lines().filter_map(|l| l.split('\t').nth(1)).collect();
        assert!(names.len() > 100, "a fresh engine reported {} functions", names.len());
        for wanted in ["SUM", "AND", "OR", "IF", "WEEKDAY", "TODAY", "NOW", "ROW", "COLUMN"] {
            assert!(names.contains(&wanted), "the cold registry has no {wanted}");
        }

        // And the warm answer is the SAME answer. Loading a workbook registers the builtins again
        // through the eval engine's own constructor, so this is where a partial cold registry
        // would show up: the managed side caches the first answer, and a document that grew after
        // it would make the cached copy disagree with the engine an evaluating run is using.
        let blob = one_cell_workbook();
        let mut wb: *mut c_void = core::ptr::null_mut();
        assert_eq!(
            rendlio_recalc_v1_load_workbook(engine, blob.as_ptr(), blob.len(), &mut wb),
            OK,
            "load_workbook"
        );
        assert_eq!(cold, registry(engine), "loading a workbook changed the registry");

        rendlio_recalc_v1_destroy_wb(wb);
        rendlio_recalc_v1_destroy(engine);
    }
}
