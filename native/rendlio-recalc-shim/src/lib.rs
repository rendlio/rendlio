//! `rendlio-recalc-shim` — FS-11 §5.1's thin Rust crate over the external formula engine, and the
//! only thing in this repository that links it.
//!
//! The engine is Formualizer, pinned at `v0.9.3`
//! (`docs/adr/019-external-formula-engine-formatting-evaluation.md`). Swapping engines is a shim
//! rebuild; the C# side does not change. What this crate exports is the C ABI FS-11 §5.2 fixes,
//! versioned `rendlio_recalc_v1_*`.
//!
//! **Scope.** This crate evaluates the formulas of conditional-formatting rules (FS-11 §2.7) and
//! calculates the cells of a workbook whose formulas have no results (§3, [`calculate`]). Both go through
//! the same evaluator ([`evaluate`]), so what was measured of it for the one holds for the other.
//!
//! **One entry point for rules, in two forms.** FS-11 §5.2 gives the rules exactly one evaluating export —
//! [`rendlio_recalc_v1_evaluate_formatting`] — and the request's cell list selects between the
//! analysis form (empty) and the evaluating form (non-empty). §4's `PrepareExpression` and
//! `EvaluateExpressions` are that call's two forms rather than two exports, which is ADR-019's
//! `OPEN-E` ruling, recorded as FS-11 OPEN-15. The two-phase split survives whole inside the
//! crate — [`analyse`] and [`evaluate_cells`] below — because the preflight still has to finish
//! before a value is computed; what moved is where the seam is spelled.
//!
//! | FS | Carried by |
//! |---|---|
//! | FS-11 §5.2 C ABI | the `rendlio_recalc_v1_*` entry points below |
//! | FS-11 §5.2 one entry point | [`rendlio_recalc_v1_evaluate_formatting`], both forms |
//! | FS-11 §2.7 (g) case 1 vs 2 | [`rendlio_recalc_v1_engine_info`], readable after a `load_workbook` fault |
//! | FS-11 §5.4 isolation | the injected clock is the only clock; no filesystem, network or RNG call in this crate |
//! | FS-11 §3.2 structural limits | [`preflight`] — the engine enforces only nesting, and at 72 |
//! | FS-11 §3.4 excluded-by-design | [`preflight::EXCLUDED`], reported by the analysis form and refused by both |
//! | FS-11 §3.3 "never just the first" | [`preflight::Inspection`] collects every violation in one walk |
//! | FS-11 §4 `RelativeExtent` | [`reanchor::relative_extent`], over exactly the parts [`reanchor::reanchor`] moves |
//! | FS-11 §1 constraint 1 | [`names`], [`shape`], [`corrections`] and [`reanchor`] walk the AST; no formula text is ever rewritten |
//! | ADR-002 | the engine computes every value; [`corrections`] answers what it answers differently from Excel, and [`criteria`] and [`lookup`] look at the cells themselves where Excel looks at them in a way of its own |
//! | FS-11 §2.7 (f) | [`evaluate::MOST`], the work that the rules of one workbook may be |
//! | FS-11 §1 constraint 2 | [`rendlio_recalc_v1_load_workbook`] takes VALUES only; [`rendlio_recalc_v1_load_formulas`] takes the formulas and no saved result of one |
//! | FS-11 §3.2 what a formula means | [`calculate`] puts them in order; [`intersect`], [`tables`] and [`names`] write out what an ordinary formula, a table and a name mean |
//! | FS-11 §3.4 functions | [`functions`], where the engine's answer is not Excel's; [`shown`], `TEXT`, which the caller writes |
//! | FS-11 §3.7 | every fault is a nonzero status plus [`rendlio_recalc_v1_last_error`]; a panic is caught at the boundary and becomes one |
//! | FS-04 §5.1 | [`reanchor::reanchor`], wrap included |
//! | FS-11 OPEN-1 | [`wire`], the columnar format ADR-019 decision 5 measured |
//!
//! **Thread safety.** One engine handle per conversion, and a handle is used from one thread at a
//! time. The mutable statics are two and both per thread: the bootstrap error slot below, for faults
//! raised before an engine handle is available, and the note [`corrections`] leaves when it cannot
//! answer, which is taken back before the evaluation that left it ends. Two engine handles never
//! share state: each owns its own workbook, its own evaluation config and its own error slot, so two
//! conversions running side by side cannot observe each other. The engine's function registry is one
//! for the process: its functions are added once, and after that it is only read.

pub mod brackets;
pub mod calculate;
pub mod cells;
pub mod corrections;
pub mod criteria;
pub mod evaluate;
pub mod functions;
pub mod given;
pub mod intersect;
pub mod lookup;
pub mod names;
pub mod pattern;
pub mod preflight;
pub mod reading;
pub mod reanchor;
pub mod shape;
pub mod shown;
pub mod tables;
pub mod wire;

use std::cell::RefCell;
use std::collections::HashSet;
use std::os::raw::{c_int, c_void};
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::sync::atomic::AtomicU64;
use std::sync::{Arc, Mutex, OnceLock};

use chrono::{DateTime, TimeZone, Utc};
use formualizer_common::{DateSystem, ExcelError, ExcelErrorKind, LiteralValue};
use formualizer_eval::engine::DeterministicMode;
use formualizer_eval::timezone::TimeZoneSpec;
use formualizer_parse::parser::ASTNode;
use formualizer_workbook::{Workbook, WorkbookConfig};

pub use preflight::{
    Inspection, Refusal, EXCLUDED, MAX_ARGS, MAX_FORMULA_CHARS, MAX_NESTING_DEPTH,
};

// -- status codes -------------------------------------------------------------------------------

/// The call succeeded.
pub const OK: c_int = 0;
/// A null pointer or an out-of-range handle id.
pub const ERR_ARGUMENT: c_int = 1;
/// A request blob this crate could not read: wrong magic, truncated, invalid UTF-8, trailing bytes.
pub const ERR_WIRE: c_int = 2;
/// An engine fault — FS-11 §3.7's "engine returns an evaluation fault" row. What it costs depends
/// on which export returned it (§5.2): out of the formatting scope's entry point it is §2.7 (g)
/// case 2's per-rule `EngineFault` refusal and never an exit code; out of
/// [`rendlio_recalc_v1_calculate`] it leaves the workbook uncalculated (§3.7).
pub const ERR_ENGINE: c_int = 3;
/// A **per-rule refusal**, not a fault: an excluded-by-design function (FS-11 §3.4, the W6100
/// path), an external reference (§2.7 (c) row 3, W6101), an array formula (row 4), a structured
/// table reference (row 5), an unresolvable defined name (row 6, W6104) or a formula the engine's
/// parser rejects (row 7, W6105).
///
/// FS-11 §5.2 reads this status and [`ERR_LIMIT`] "before anything else": in the formatting scope
/// the adapter turns them into §4's populated `ExpressionRefusal` and goes on to the next rule,
/// which is the ordinary outcome of a call rather than an error. Out of [`rendlio_recalc_v1_calculate`]
/// it is a value that came up while calculating and that Excel reads in a way nobody knows (§3.3).
///
/// Deliberately NOT a cell-level error value. FS-04 §5.1 reads an error operand as "this rule does
/// not match this cell", so writing `#NAME?` into the covered cells would spell a refused rule as
/// one that silently matches nothing — the opposite outcome from the same input.
pub const ERR_REFUSED: c_int = 4;
/// A structural-limit breach — FS-11 §3.2's maxima, §2.7 (c) row 8, W6109. A different FS row from
/// [`ERR_REFUSED`], so a different status; in the formatting scope it is the same kind of per-rule refusal.
pub const ERR_LIMIT: c_int = 5;
/// A panic was caught at the ABI boundary. FS-11 §3.7's fault row, exit 5 — and never an abort,
/// which would take the host process down with no output, no compat report and no exit code.
pub const ERR_PANIC: c_int = 6;

/// The parser accepted the expression. [`wire::MAGIC_PREPARED`]'s rejection word.
pub const PARSE_ACCEPTED: u32 = 0;
/// The engine's parser rejected the expression; the reason is in `last_error`. FS-11 §2.7 (c) row
/// 7, §3.3 step 2's W6105.
///
/// Carried in the analysis form's payload **as well as** in its [`ERR_REFUSED`] status, which is
/// what lets one analysis pass measure every rule of a workbook: the status refuses this rule and
/// the payload says why, and neither stops the caller asking about the next one.
pub const PARSE_REJECTED: u32 = 1;

// -- buffers ------------------------------------------------------------------------------------

/// An engine-allocated buffer. Freed only by [`rendlio_recalc_v1_free`] — FS-11 §5.2.
///
/// `Debug` prints the pointer and the two lengths and never dereferences: a buffer whose contents
/// are a fault's absence of them has nothing to show, and a formatter that read `len` bytes from a
/// dangling `ptr` would be a use-after-free in a diagnostic.
#[derive(Debug)]
#[repr(C)]
pub struct RBuf {
    pub ptr: *mut u8,
    pub len: usize,
    cap: usize,
}

impl RBuf {
    /// The zero value, and what a faulting call leaves in `*out`. The one documented exception is
    /// the analysis form of [`rendlio_recalc_v1_evaluate_formatting`], whose per-rule refusal
    /// writes its payload beside a nonzero status — see that function for why, and for the
    /// obligation it puts on the caller to free it.
    pub fn empty() -> Self {
        Self { ptr: core::ptr::null_mut(), len: 0, cap: 0 }
    }

    fn from_vec(mut v: Vec<u8>) -> Self {
        let b = Self { ptr: v.as_mut_ptr(), len: v.len(), cap: v.capacity() };
        core::mem::forget(v);
        b
    }
}

// -- handles ------------------------------------------------------------------------------------

/// The frozen evaluation parameters, read once from `create`'s options blob.
pub struct EvalOptions {
    /// The instant `TODAY()` and `NOW()` are bound to. Required to be an exact UTC midnight, which
    /// is what makes FS-11's "NOW = midnight" hold by construction rather than by convention.
    pub reference_instant: DateTime<Utc>,
    pub timezone: String,
}

/// The error slot. Shared by an engine and every workbook it loaded, so a fault raised inside a
/// workbook call is readable through `last_error(engine)` — which is the only handle FS-11 §5.2's
/// `last_error` signature takes.
pub(crate) type ErrorSlot = Arc<Mutex<String>>;

pub struct Engine {
    opts: EvalOptions,
    last_error: ErrorSlot,
}

/// One expression, parsed once at its anchor and inspected once. Re-anchoring is a walk over this
/// AST per covered cell, so a rule that covers 10,000 cells is parsed once rather than 10,000
/// times — the cost ADR-019 decision 5's wire format exists to avoid paying again on the wire.
struct Prepared {
    sheet_index: usize,
    anchor_row: u32,
    anchor_col: u32,
    /// What the engine is given: names written out, one-value calls written out over their cells,
    /// and the differences from Excel corrected. Absent for a refused expression.
    ast: Option<ASTNode>,
    /// The same with every part that is one value for the whole rule computed, on the first ask.
    settled: OnceLock<ASTNode>,
    /// The work its evaluation was so far ([`evaluate::MOST`]).
    spent: AtomicU64,
    inspection: Inspection,
    parse_status: u32,
    /// FS-11 §4's `RelativeExtent`, measured once at analysis. It is a property of (expression,
    /// origin) and both are fixed here, so re-deriving it per response would be re-walking a tree
    /// for an answer that cannot have changed.
    extent: reanchor::Extent,
}

pub struct WorkbookHandle {
    wb: Workbook,
    sheet_names: Vec<String>,
    /// Where each sheet holds something.
    book: cells::Book,
    dates: DateSystem,
    names: names::Names,
    /// Interior mutability because the analysis form takes the handle by shared pointer, as
    /// every entry point does. A `Mutex` rather than a `RefCell` so that a caller which does hand
    /// one handle between threads cannot trip a non-atomic borrow counter.
    prepared: Mutex<Vec<Prepared>>,
    /// The work all of them were.
    spent: AtomicU64,
    last_error: ErrorSlot,
}

thread_local! {
    /// Errors raised before an engine handle exists — a malformed options blob, or a null handle
    /// on a call that therefore has no slot to write into.
    static BOOTSTRAP_ERROR: RefCell<String> = const { RefCell::new(String::new()) };
}

fn record(slot: Option<&ErrorSlot>, msg: impl Into<String>) {
    let m = msg.into();
    match slot {
        Some(s) => {
            if let Ok(mut guard) = s.lock() {
                *guard = m;
            }
        }
        None => BOOTSTRAP_ERROR.with(|b| *b.borrow_mut() = m),
    }
}

/// An error crossing the ABI: the message, plus the status it goes back as. A bare string is an
/// engine fault; the refusal paths construct the status explicitly.
#[derive(Debug)]
pub(crate) struct ShimError {
    pub(crate) code: c_int,
    pub(crate) message: String,
}

impl From<String> for ShimError {
    fn from(message: String) -> Self {
        Self { code: ERR_ENGINE, message }
    }
}

impl From<&str> for ShimError {
    fn from(message: &str) -> Self {
        Self { code: ERR_WIRE, message: message.to_string() }
    }
}

impl From<Refusal> for ShimError {
    fn from(r: Refusal) -> Self {
        let code = match r {
            Refusal::Structural(_) => ERR_LIMIT,
            Refusal::Profile(_) => ERR_REFUSED,
        };
        Self { code, message: r.to_string() }
    }
}

/// The ABI boundary, and the only place in this crate that may be entered from C.
///
/// Every `extern "C"` function below runs its **whole** body inside this — null checks, handle
/// dereference and error-slot clone included. That is a rule about where the prologue goes rather
/// than an observation about what can unwind: nothing in those few lines can realistically panic
/// today, but the sentence is this crate's entire panic-safety argument, and a later edit that adds
/// a fallible step to a prologue sitting outside the closure would be outside the `catch_unwind`
/// the sentence promises. A panic is caught and becomes
/// [`ERR_PANIC`] with the payload as the recorded message — FS-11 §3.7's fault row — because a
/// native library that unwinds into a .NET frame is undefined behaviour and one that aborts takes
/// the CLI down with no output, no compat report and none of §3.7's exit codes. That failure mode
/// is precisely what ADR-019 §Items 4, 5 and 10 disqualified the alternative engine over, and it
/// would be a poor joke to reproduce it here.
///
/// It is also why this crate's own `Cargo.toml` release profile does NOT set `panic = "abort"`:
/// `catch_unwind` cannot catch anything under it. (There is no `native/Cargo.toml` and there must
/// not be — a workspace root there would move `Cargo.lock` off the one path
/// `spec/dependency-policy.json`, `tools/licence-gate` and `.github/dependabot.yml` all name.)
pub fn guard<F>(slot: Option<&ErrorSlot>, body: F) -> c_int
where
    F: FnOnce() -> c_int,
{
    match catch_unwind(AssertUnwindSafe(body)) {
        Ok(code) => code,
        Err(payload) => {
            let what = payload
                .downcast_ref::<&str>()
                .map(|s| (*s).to_string())
                .or_else(|| payload.downcast_ref::<String>().cloned())
                .unwrap_or_else(|| "a panic with a payload of an unknown type".to_string());
            record(slot, format!("the shim panicked and did not abort: {what}"));
            ERR_PANIC
        }
    }
}

/// The stack of [`with_room`]. It is address space, and a formula takes of it what it needs: four
/// kilobytes for each operator of a chain, and more than sixteen where the compiler was asked for speed.
const ROOM: usize = if cfg!(debug_assertions) { 1 << 28 } else { 1 << 26 };

/// How often a node of a formula was looked at. The tests ask, to hold that a formula within a formula is
/// not twice the work with every level. The library that is shipped counts nothing.
pub(crate) mod work {
    #[cfg(test)]
    thread_local! {
        static DONE: core::cell::Cell<u64> = const { core::cell::Cell::new(0) };
    }

    #[inline]
    pub(crate) fn add(_looks: u64) {
        #[cfg(test)]
        DONE.with(|done| done.set(done.get() + _looks));
    }

    pub(crate) fn done() -> u64 {
        #[cfg(test)]
        return DONE.with(core::cell::Cell::get);
        #[cfg(not(test))]
        0
    }
}

/// Something a thread hands to another one and waits for.
struct Lent<T>(T);

// SAFETY: [`with_room`] is the only place that makes one, and there one of the two threads does nothing
// until the other has ended. So what is lent is never used by both, and each sees what the other did.
unsafe impl<T> Send for Lent<T> {}

/// Runs `body` on a stack that holds a formula of [`preflight::MAX_LEVELS`], whatever the caller has:
/// a server gives a thread one megabyte or less, and a stack that runs over ends the process, with
/// nothing [`guard`] could catch. A panic goes on in the caller.
pub(crate) fn with_room<T>(body: impl FnOnce() -> T) -> T {
    let body = Lent(body);
    let work = move || {
        let whole = body;
        let done = (whole.0)();
        Lent((done, work::done()))
    };
    std::thread::scope(|scope| {
        let thread = std::thread::Builder::new().stack_size(ROOM).spawn_scoped(scope, work);
        match thread.expect("a thread for the formulas").join() {
            Ok(Lent((done, looks))) => {
                work::add(looks);
                done
            }
            Err(panic) => std::panic::resume_unwind(panic),
        }
    })
}

// -- C ABI: lifecycle ---------------------------------------------------------------------------

/// Create an engine handle from an options blob (`wire::MAGIC_OPTIONS`).
///
/// # Safety
/// `opts`/`len` must describe a readable options blob; `out_engine` must be a writable pointer.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_create(
    opts: *const u8,
    len: usize,
    out_engine: *mut *mut c_void,
) -> c_int {
    guard(None, || {
        if opts.is_null() || out_engine.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let blob = core::slice::from_raw_parts(opts, len);
        match parse_options(blob) {
            Ok(o) => {
                let e =
                    Box::new(Engine { opts: o, last_error: Arc::new(Mutex::new(String::new())) });
                *out_engine = Box::into_raw(e) as *mut c_void;
                OK
            }
            Err(m) => {
                record(None, m);
                ERR_WIRE
            }
        }
    })
}

/// Seconds in one day — the modulus the reference instant must be a multiple of.
const SECONDS_PER_DAY: i64 = 86_400;

fn parse_options(blob: &[u8]) -> Result<EvalOptions, String> {
    let mut r = wire::Reader::new(blob);
    r.expect_magic(wire::MAGIC_OPTIONS)?;
    let secs = r.i64()?;
    let tz = r.string()?;
    // FS-11 §3.5 pins the seed too. The engine's PRNG is seeded rather than entropy-backed
    // (ADR-019 §Isolation) and every function that could observe it is on `EXCLUDED`, so the shim
    // reads the field for wire compatibility and does not plumb it further.
    let _seed = r.u64()?;
    if !r.at_end() {
        return Err("trailing bytes after the options blob".to_string());
    }
    if tz != "UTC" {
        // FS-11 §3.5 fixes the zone at UTC. Accepting another one silently would make two runs of
        // the same bytes disagree, which is the whole point of the frozen parameters.
        return Err(format!("only the UTC timezone is supported, not '{tz}'"));
    }
    if secs.rem_euclid(SECONDS_PER_DAY) != 0 {
        // NOW() is bound to this instant, and FS-11 wants it at midnight. Requiring it rather than
        // rounding to it keeps the contract checkable from the caller's side: a caller that sends
        // a time-of-day learns so, instead of silently getting a different NOW() than it asked for.
        return Err(format!(
            "the reference date must be an exact UTC midnight (a multiple of {SECONDS_PER_DAY} \
             seconds since the epoch), because NOW() is bound to it; got {secs}"
        ));
    }
    let now = Utc
        .timestamp_opt(secs, 0)
        .single()
        .ok_or_else(|| "the reference date is not a representable instant".to_string())?;
    Ok(EvalOptions { reference_instant: now, timezone: tz })
}

/// # Safety
/// `engine` must be a handle from [`rendlio_recalc_v1_create`], or null.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_destroy(engine: *mut c_void) {
    let _ = guard(None, || {
        if !engine.is_null() {
            drop(Box::from_raw(engine as *mut Engine));
        }
        OK
    });
}

/// # Safety
/// `wb` must be a handle from [`rendlio_recalc_v1_load_workbook`], or null.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_destroy_wb(wb: *mut c_void) {
    let _ = guard(None, || {
        if !wb.is_null() {
            drop(Box::from_raw(wb as *mut WorkbookHandle));
        }
        OK
    });
}

/// # Safety
/// `buf` must have come from this library and must not be freed twice. Freeing is idempotent
/// against the same `RBuf` because the pointer is nulled, but never against a copy of it.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_free(buf: *mut RBuf) {
    let _ = guard(None, || {
        if buf.is_null() {
            return OK;
        }
        let b = &mut *buf;
        if !b.ptr.is_null() {
            drop(Vec::from_raw_parts(b.ptr, b.len, b.cap));
            *b = RBuf::empty();
        }
        OK
    });
}

/// The message behind the last nonzero status, UTF-8, not NUL-terminated.
///
/// # Safety
/// `engine` may be null (the thread's bootstrap slot is read then); `out` must be writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_last_error(
    engine: *mut c_void,
    out: *mut RBuf,
) -> c_int {
    guard(None, || {
        if out.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let msg = if engine.is_null() {
            BOOTSTRAP_ERROR.with(|b| b.borrow().clone())
        } else {
            let e = &*(engine as *mut Engine);
            e.last_error.lock().map(|g| g.clone()).unwrap_or_default()
        };
        *out = RBuf::from_vec(msg.into_bytes());
        OK
    })
}

// -- C ABI: engine identity -----------------------------------------------------------------------

/// The engine behind this shim, as FS-11 §4's `EngineInfo.Name` reports it. ADR-019 decision 7
/// chose it; swapping engines is a shim rebuild and this constant moves with the dependency.
pub const ENGINE_NAME: &str = "Formualizer";

/// The engine's pinned version — ADR-019 decision 7's tag `v0.9.3`, and the version
/// `Cargo.lock` resolves `formualizer-workbook` to.
///
/// Written here rather than read from the dependency because no linked crate exposes its own
/// version at runtime, and asserted against the lock by
/// `tests::the_reported_engine_version_is_the_one_cargo_lock_resolved` rather than trusted: a
/// dependency bump that left this string behind would put a false identity in every compat report,
/// which FS-11 §2.7 (e) makes part of what "identical options" means.
pub const ENGINE_VERSION: &str = "0.9.3";

/// The `v1` in every exported symbol, as FS-11 §4's `EngineInfo.AbiVersion`. It changes when the
/// C ABI changes shape, which is a new set of `rendlio_recalc_v2_*` symbols and not a silent bump.
pub const ABI_VERSION: u32 = 1;

/// The engine's name, pinned version and ABI version — FS-11 §4's `EngineInfo`, in
/// [`wire::MAGIC_ENGINE_INFO`]'s shape.
///
/// **An engine-level export, and that is the whole point of it** (FS-11 §5.2). §2.7 (g)'s two
/// cases are told apart by whether an engine identity exists to report: a `create` that failed is
/// case 1 (`EngineUnavailable`, nulls in the report), while a `load_workbook` that failed is case 2
/// (`EngineFault`) — "it is handed an engine handle `create` has already returned, so the identity
/// is readable and is reported". Taking the workbook handle here instead would collapse the two,
/// because the case that most needs the identity is the one with no workbook.
///
/// # Safety
/// `engine` must be a live handle from [`rendlio_recalc_v1_create`]; `out` must be writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_engine_info(
    engine: *mut c_void,
    out: *mut RBuf,
) -> c_int {
    // Two frames, as `load_workbook` has: a caller holding an engine handle reads
    // `rendlio_recalc_v1_last_error(engine, …)`, which reads the ENGINE's slot, so a panic in the
    // body has to be recorded there and not into the thread's bootstrap slot. The outer frame
    // covers the null checks, which have no engine to write to yet.
    guard(None, || {
        if engine.is_null() || out.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        // The handle is REQUIRED and its data is not read. The identity is a property of the build
        // — one engine, one pinned version, compiled in — so there is nothing per-handle to report.
        // Requiring it anyway is what keeps FS-11 §2.7 (g)'s two cases apart: a caller with no
        // handle cannot ask, which is case 1's `null` name and version. The dereference below
        // exists only to reach the error slot a fault in this body must be recorded against.
        let e = &*(engine as *mut Engine);
        let slot = e.last_error.clone();
        guard(Some(&slot), || {
            let mut w = wire::Writer::new(wire::MAGIC_ENGINE_INFO);
            w.string(ENGINE_NAME);
            w.string(ENGINE_VERSION);
            w.u32(ABI_VERSION);
            *out = RBuf::from_vec(w.finish());
            OK
        })
    })
}

// -- C ABI: the function registry -----------------------------------------------------------------

/// Every function name the engine has registered, one `namespace\tname` pair per line, UTF-8,
/// sorted so two calls in one process return byte-identical buffers.
///
/// FS-11 §4 makes this the runtime source of truth that CI asserts is a superset of
/// `spec/recalc-profile-v1.yaml`, so it enumerates the registry rather than echoing a list the
/// shim already knows.
///
/// **The answer does not depend on what else the caller has done first**, which is a property this
/// function has to establish rather than inherit — see the body.
///
/// # Safety
/// `engine` must be a live handle; `out` must be writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_supported_functions(
    engine: *mut c_void,
    out: *mut RBuf,
) -> c_int {
    // Two frames, for the reason given on `rendlio_recalc_v1_engine_info`: the caller has a handle
    // and will read the engine's slot, so that is where a panic in this body belongs.
    guard(None, || {
        if engine.is_null() || out.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let e = &*(engine as *mut Engine);
        let slot = e.last_error.clone();
        guard(Some(&slot), || {
            // THE REGISTRY IS PROCESS-GLOBAL AND BUILT ON DEMAND, so without this line the answer
            // depends on call order. `formualizer_eval`'s builtins are registered by
            // `builtins::load_builtins()`, and the only thing upstream that calls it is
            // `engine::Engine::new` — which this crate reaches in `load_workbook` and nowhere else.
            // A caller that asks before it has loaded a workbook therefore got an EMPTY snapshot,
            // and FS-11 §4 has the managed side query this once at startup and cache it, so that
            // emptiness became the engine's answer for the life of the handle rather than a
            // transient.
            //
            // `ensure_builtins_loaded` is the upstream's own idempotent, thread-safe entry point (a
            // `OnceCell` around the same `load_builtins`), so the call costs one relaxed load on
            // every path that already registered them — including the ordinary one, where a
            // workbook was loaded first.
            formualizer_workbook::ensure_builtins_loaded();
            let mut names: Vec<String> = formualizer_eval::function_registry::snapshot_registered()
                .into_iter()
                // With its other spellings: `RANK` is one of `RANK.EQ`.
                .flat_map(|(ns, name, function)| {
                    let other = function.aliases().iter().map(|alias| alias.to_string());
                    let all: Vec<_> = other.chain([name]).collect();
                    all.into_iter().map(move |name| format!("{ns}\t{name}"))
                })
                .collect();
            names.sort_unstable();
            names.dedup();
            let mut s = names.join("\n");
            s.push('\n');
            *out = RBuf::from_vec(s.into_bytes());
            OK
        })
    })
}

// -- C ABI: loading a workbook --------------------------------------------------------------------

/// Build the values-only model.
///
/// **No formula is ever ingested**: a formula cell in the source workbook contributes its cached
/// value and nothing else, which is what makes FS-11 §1 constraint 2 ("never mix fresh and stale")
/// hold by construction rather than by discipline. There is no code path in this crate that could
/// put a formula into the model, so nothing is recalculated on load and nothing can be.
///
/// # Safety
/// `engine` must be live; `blob`/`len` must describe a readable workbook blob; `out_wb` writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_load_workbook(
    engine: *mut c_void,
    blob: *const u8,
    len: usize,
    out_wb: *mut *mut c_void,
) -> c_int {
    // The prologue is INSIDE a guard — see [`guard`] for why that is a rule rather than a
    // precaution — and the body is inside a second one. Two frames because the engine's error slot
    // is only reachable THROUGH the prologue: the outer guard covers the null checks and the
    // dereference with nowhere but the thread's bootstrap slot to write, and the inner one covers
    // everything after, where a panic has an engine to be recorded against.
    guard(None, || {
        if engine.is_null() || blob.is_null() || out_wb.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let e = &*(engine as *mut Engine);
        let slot = e.last_error.clone();
        guard(Some(&slot), || match load_workbook(e, core::slice::from_raw_parts(blob, len)) {
            Ok(h) => {
                *out_wb = Box::into_raw(Box::new(h)) as *mut c_void;
                OK
            }
            Err(err) => {
                record(Some(&e.last_error), err.message);
                err.code
            }
        })
    })
}

/// How many rows the engine keeps together in one piece of a column (`chunk_rows` of its sheets).
const PIECE: u32 = 32 * 1024;

/// Readies a sheet for values at these places, and says for how many cells the engine keeps something.
///
/// It makes a new column as high as the sheet is by then, and every column higher with each further row.
/// One stray letter in the last cell takes a byte for each of 17,179,869,184 cells, and one at the end of
/// a row of a long list takes minutes. In a sheet of more than one piece of rows it keeps only the pieces
/// with a value in them. Where those are less, the sheet is given its last row before its first value.
fn ready(wb: &mut Workbook, sheet: &str, places: &[(u32, u32)]) -> u64 {
    let last = places.iter().map(|&(row, _)| row).max().unwrap_or(1);
    let high = |piece: u32| u64::from(PIECE.min(last.saturating_sub(piece * PIECE)));
    let pieces: HashSet<(u32, u32)> =
        places.iter().map(|&(row, col)| (row.saturating_sub(1) / PIECE, col)).collect();
    let first = pieces.iter().filter(|&&(piece, _)| piece == 0);
    let wide = first.clone().map(|&(_, col)| col).max().unwrap_or(1);
    let whole = u64::from(wide) * high(0);
    let parts = first.count() as u64 * u64::from(PIECE);
    if parts < whole {
        for row in [1, last.max(PIECE + 1)] {
            wb.set_value(sheet, row, 1, LiteralValue::Empty).ok();
        }
    }
    let below = pieces.iter().filter(|&&(piece, _)| piece > 0);
    whole.min(parts) + below.map(|&(piece, _)| high(piece)).sum::<u64>()
}

fn load_workbook(e: &Engine, blob: &[u8]) -> Result<WorkbookHandle, ShimError> {
    let mut r = wire::Reader::new(blob);
    r.expect_magic(wire::MAGIC_WORKBOOK)?;
    let dates = read_date_system(&mut r)?;
    let mut wb = new_workbook(e, dates);

    let mut sheet_names = Vec::new();
    let mut held = Vec::new();
    let mut room = 0u64;
    for (name, cells) in read_sheets(&mut r)? {
        wb.add_sheet(&name).ok();
        let places: Vec<(u32, u32)> = cells.iter().map(|&(row, col, _)| (row, col)).collect();
        // Asked before the engine keeps any of it, and over all sheets: ten thousand values far from each other
        // are a file of 30 KB.
        room += ready(&mut wb, &name, &places);
        if room > evaluate::WIDEST {
            return Err(ShimError {
                code: ERR_LIMIT,
                message: format!("the values of {name} lie too far apart to be read"),
            });
        }
        held.push(places);
        for (row, col, value) in cells {
            wb.set_value(&name, row, col, value)
                .map_err(|err| format!("set_value at {name}!R{row}C{col}: {err}"))?;
        }
        sheet_names.push(name);
    }
    let names = read_names(&mut r, &sheet_names, false)?;
    if !r.at_end() {
        return Err("trailing bytes after the workbook blob".into());
    }
    Ok(WorkbookHandle {
        wb,
        sheet_names,
        book: cells::Book::new(held, dates),
        dates,
        names,
        prepared: Mutex::new(Vec::new()),
        spent: AtomicU64::new(0),
        last_error: e.last_error.clone(),
    })
}

fn read_date_system(r: &mut wire::Reader<'_>) -> Result<DateSystem, ShimError> {
    match r.u8()? {
        wire::DATE_SYSTEM_1900 => Ok(DateSystem::Excel1900),
        wire::DATE_SYSTEM_1904 => Ok(DateSystem::Excel1904),
        other => Err(ShimError { code: ERR_WIRE, message: format!("unknown date system {other}") }),
    }
}

/// An engine without a cell in it, bound to the run's clock.
///
/// The clock and the date system are set at CONSTRUCTION rather than after it. The date system
/// decides what serial `TODAY()` answers with, and `DeterministicMode` is the only clock the
/// engine has at all — `system-clock` is compiled out (ADR-019 decision 3), so there is no
/// ambient time for an unset field to fall back to.
fn new_workbook(e: &Engine, dates: DateSystem) -> Workbook {
    let mut config = WorkbookConfig::interactive();
    config.eval.date_system = dates;
    config.eval.deterministic_mode = DeterministicMode::Enabled {
        timestamp_utc: e.opts.reference_instant,
        timezone: TimeZoneSpec::Utc,
    };
    Workbook::new_with_config(config)
}

/// The cells of one sheet that hold something, by row and column.
type SheetCells = Vec<(u32, u32, LiteralValue)>;

/// Every sheet of the snapshot, by its name.
fn read_sheets(r: &mut wire::Reader<'_>) -> Result<Vec<(String, SheetCells)>, ShimError> {
    // `Vec::new()`, NOT `with_capacity(sheet_count)`. The count is a field in the blob and nothing
    // has bounded it yet: a 13-byte blob saying `0xFFFFFFFF` would ask for 4,294,967,295 × 24 bytes
    // (~96 GiB), the allocator would refuse, and `handle_alloc_error` ABORTS — which is not a panic,
    // so `guard`'s `catch_unwind` cannot see it and the process dies with no status, no
    // `last_error` and none of FS-11 §3.7's exit codes. That is the one outcome this crate spends
    // two paragraphs (`guard`, and `Cargo.toml`'s release profile) arguing it must never produce.
    //
    // Growing instead costs a few reallocations on the real path and makes the loop self-bounding:
    // `r.string()?` fails on the first read past the end of the blob. Every other count in this
    // function is already read through the blob before it sizes anything — `r.bytes(n)?` at the top
    // of the cell block, `pool_len` likewise — so this was the one site where a field decided an
    // allocation the buffer had not yet proved it could fill.
    let sheet_count = r.u32()? as usize;
    let mut sheets = Vec::new();
    for _ in 0..sheet_count {
        let name = r.string()?;
        let n = r.u32()? as usize;
        let kinds = r.bytes(n)?.to_vec();
        let mut nums = Vec::with_capacity(n);
        for _ in 0..n {
            nums.push(r.f64()?);
        }
        let mut offs = Vec::with_capacity(n + 1);
        for _ in 0..=n {
            offs.push(r.u32()? as usize);
        }
        let pool_len = r.u32()? as usize;
        let pool = r.bytes(pool_len)?;
        let mut cells = Vec::with_capacity(n);
        for i in 0..n {
            let row = r.u32()?;
            let col = r.u32()?;
            let text = || -> Result<&str, ShimError> {
                let (a, z) = (offs[i], offs[i + 1]);
                if z < a || z > pool.len() {
                    return Err(ShimError {
                        code: ERR_WIRE,
                        message: "string offsets out of range".to_string(),
                    });
                }
                core::str::from_utf8(&pool[a..z]).map_err(|_| ShimError {
                    code: ERR_WIRE,
                    message: "invalid utf-8 in the string pool".to_string(),
                })
            };
            let value = match kinds[i] {
                // Excel knows one zero, and a file can hold a negative one.
                wire::KIND_NUMBER => LiteralValue::Number(nums[i] + 0.0),
                wire::KIND_TEXT => LiteralValue::Text(text()?.to_owned()),
                wire::KIND_BOOL_TRUE => LiteralValue::Boolean(true),
                wire::KIND_BOOL_FALSE => LiteralValue::Boolean(false),
                wire::KIND_EMPTY => continue, // an empty cell is an absent cell
                wire::KIND_ERROR => LiteralValue::Error(error_from_code(nums[i])?),
                other => {
                    return Err(ShimError {
                        code: ERR_WIRE,
                        message: format!("unknown cell kind {other}"),
                    })
                }
            };
            cells.push((row, col, value));
        }
        sheets.push((name, cells));
    }
    Ok(sheets)
}

/// The defined names of the snapshot.
///
/// They stay texts here and never reach the engine: a formula that reads one gets it written out
/// where it stands ([`names`]). One that cannot be is kept with its reason and refuses the formulas
/// that read it, which is all FS-11 §2.7 (c) row 6 lets it cost a rule. A scope that names no sheet
/// is a corrupt blob, and that is fatal like every other one.
fn read_names(
    r: &mut wire::Reader<'_>,
    sheets: &[String],
    is_for_cells: bool,
) -> Result<names::Names, ShimError> {
    let mut names = names::Names::default();
    names.is_for_cells = is_for_cells;
    if is_for_cells {
        names.sheets = sheets.to_vec();
    }
    for _ in 0..r.u32()? {
        let name = r.string()?;
        let scope = r.u32()?;
        let text = r.string()?;
        let sheet = match scope {
            wire::SCOPE_WORKBOOK => None,
            sheet if (sheet as usize) < sheets.len() => Some(sheet as usize),
            _ => {
                return Err(format!(
                    "defined name {name} scopes a sheet the workbook does not have"
                )
                .into())
            }
        };
        names.declare(&name, sheet, &text);
    }
    Ok(names)
}

/// One formula text as a tree. A `cfRule` and a `definedName` store theirs without the `=` that
/// tells the engine's parser it is a formula; without it the parser hands the characters back as a
/// text, and every rule would silently match nothing.
pub(crate) fn parse_formula(text: &str) -> Result<ASTNode, String> {
    let text = brackets::to_the_letter(text);
    let tree = if text.starts_with('=') {
        formualizer_parse::parse(text.as_ref())
    } else {
        formualizer_parse::parse(format!("={text}"))
    }
    .map_err(|e| format!("{e:?}"))?;
    if text.contains('[') {
        tables::apart_from_cells(&tree)
    } else {
        Ok(tree)
    }
}

/// The engine kinds that carry FS-01 §4.3's ordinals on the wire.
const ERROR_KINDS: [(f64, ExcelErrorKind); 10] = [
    (wire::ERR_NULL, ExcelErrorKind::Null),
    (wire::ERR_DIV0, ExcelErrorKind::Div),
    (wire::ERR_VALUE, ExcelErrorKind::Value),
    (wire::ERR_REF, ExcelErrorKind::Ref),
    (wire::ERR_NAME, ExcelErrorKind::Name),
    (wire::ERR_NUM, ExcelErrorKind::Num),
    (wire::ERR_NA, ExcelErrorKind::Na),
    (wire::ERR_SPILL, ExcelErrorKind::Spill),
    (wire::ERR_CALC, ExcelErrorKind::Calc),
    (wire::ERR_NAMELESS, ExcelErrorKind::Error),
];

/// One wire error code as the engine's error — or a fault, like every other unknown discriminant
/// this decoder reads. Compared as it came, so that -1, 6.5 or NaN is not cut to a neighbour.
fn error_from_code(code: f64) -> Result<ExcelError, ShimError> {
    if let Some((_, kind)) = ERROR_KINDS.iter().find(|(c, _)| *c == code) {
        return Ok(ExcelError::new(*kind));
    }
    if wire::ERR_WITHOUT_A_KIND.contains(&code) {
        return Ok(ExcelError::new(ExcelErrorKind::Error));
    }
    Err(ShimError {
        code: ERR_WIRE,
        message: format!("unknown error kind {code}; FS-01 §4.3 has the ordinals 0 to 14"),
    })
}

fn error_code_of(kind: ExcelErrorKind) -> f64 {
    // `NImpl`, `Circ` and `Cancelled` — the engine kinds FS-01 §4.3 does not name. 255 rather than
    // a guessed ordinal, with the error's own text beside it on the wire.
    ERROR_KINDS.iter().find(|(_, k)| *k == kind).map_or(wire::ERR_OTHER, |(code, _)| *code)
}

// -- C ABI: calculating the cells ------------------------------------------------------------------

/// Take a workbook and the texts of its formulas — FS-11 §3.
///
/// The request is a snapshot of the workbook as [`rendlio_recalc_v1_load_workbook`] takes it, but
/// without the saved result of any formula, and after it the tables, the hidden rows and the formulas
/// themselves ([`wire::MAGIC_FORMULAS`]). They are only kept here: [`rendlio_recalc_v1_read_formulas`]
/// reads them, a slice at a time.
///
/// # Safety
/// `engine` must be live; `blob`/`len` must describe a readable blob; `out_formulas` must be writable.
/// The handle is freed with [`rendlio_recalc_v1_destroy_formulas`].
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_load_formulas(
    engine: *mut c_void,
    blob: *const u8,
    len: usize,
    out_formulas: *mut *mut c_void,
) -> c_int {
    guard(None, || {
        if engine.is_null() || blob.is_null() || out_formulas.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let e = &*(engine as *mut Engine);
        let slot = e.last_error.clone();
        guard(Some(&slot), || {
            match with_room(|| calculate::load(e, core::slice::from_raw_parts(blob, len))) {
                Ok(formulas) => {
                    *out_formulas = Box::into_raw(Box::new(formulas)) as *mut c_void;
                    OK
                }
                Err(err) => {
                    record(Some(&e.last_error), err.message);
                    err.code
                }
            }
        })
    })
}

/// Read the next formulas, and once all are read say what they are made of and put them in order.
///
/// The answer is empty while there are more, so that a caller can look at its clock in between: a file
/// of a hundred kilobytes can hold minutes of formulas. The last one ([`wire::MAGIC_FACTS`]) names every
/// call with the form of its arguments, for the caller to hold against the published profile, and
/// everything here that cannot be calculated as Excel does. **Nothing is calculated yet**, and a formula
/// that is not understood does not end the call: the caller reports all of them together.
///
/// # Safety
/// `formulas` must be a live handle from [`rendlio_recalc_v1_load_formulas`]; `out` must be writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_read_formulas(
    formulas: *mut c_void,
    out: *mut RBuf,
) -> c_int {
    guard(None, || {
        if formulas.is_null() || out.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let c = &mut *(formulas as *mut calculate::Calculation);
        let slot = c.last_error.clone();
        guard(Some(&slot), || {
            *out = RBuf::empty();
            match with_room(|| c.read()) {
                Ok(facts) if facts.is_empty() => OK,
                Ok(facts) => {
                    *out = RBuf::from_vec(facts);
                    OK
                }
                Err(err) => {
                    record(Some(&c.last_error), err.message);
                    err.code
                }
            }
        })
    })
}

/// Calculate the next `count` formulas and hand back their results ([`wire::MAGIC_RESULTS`]).
///
/// The answer can end sooner and ask how some numbers look in the format of a `TEXT`: the next call then
/// brings the texts in `blob` ([`wire::MAGIC_TEXTS`]), and `len` is 0 where nothing was asked. An answer
/// without results and without questions says that all are done.
///
/// [`ERR_REFUSED`] is Excel's answer being out of reach for values that came up, with the cell in
/// [`rendlio_recalc_v1_last_error`]. No result counts then, not even those of earlier calls: a page shows
/// all results or none (FS-11 §1 constraint 2).
///
/// # Safety
/// `formulas` must be a live handle from [`rendlio_recalc_v1_load_formulas`]; `blob`/`len` must describe
/// a readable blob, or `len` be 0; `out` must be writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_calculate(
    formulas: *mut c_void,
    count: u32,
    blob: *const u8,
    len: usize,
    out: *mut RBuf,
) -> c_int {
    guard(None, || {
        if formulas.is_null() || out.is_null() || blob.is_null() && len > 0 {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let c = &mut *(formulas as *mut calculate::Calculation);
        let slot = c.last_error.clone();
        let texts = if len == 0 { &[][..] } else { core::slice::from_raw_parts(blob, len) };
        guard(Some(&slot), || match c.calculate_with_room(count as usize, texts) {
            Ok(bytes) => {
                *out = RBuf::from_vec(bytes);
                OK
            }
            Err(e) => {
                record(Some(&c.last_error), e.message);
                *out = RBuf::empty();
                e.code
            }
        })
    })
}

/// # Safety
/// `formulas` must be a handle from [`rendlio_recalc_v1_load_formulas`], or null.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_destroy_formulas(formulas: *mut c_void) {
    let _ = guard(None, || {
        if !formulas.is_null() {
            // A tree is let go level by level as well.
            with_room(|| drop(Box::from_raw(formulas as *mut calculate::Calculation)));
        }
        OK
    });
}

// -- C ABI: the formatting scope's one entry point ------------------------------------------------

/// One conditional-formatting expression, analysed or evaluated — FS-11 §5.2's
/// `rendlio_recalc_v1_evaluate_formatting`, and the only export this scope is reached through.
///
/// The request is `(expression, anchor, cells[])` in [`wire::MAGIC_FORMATTING`]'s shape, and **the
/// cell list is what selects between the call's two forms** (FS-11 §5.2, ADR-019 `OPEN-E`, FS-11
/// OPEN-15):
///
/// * **`cells[]` empty — the analysis form**, which is §4's `PrepareExpression`. The response is a
///   [`wire::MAGIC_PREPARED`] payload: the functions used, the dependency flags, the three
///   structural measurements, the names referenced, the parser's verdict and FS-11 §4's
///   `RelativeExtent`. **No value is computed.** This is what §2.7 (c)'s preflight reads before any
///   cell of the rule is evaluated, and preparing every rule first is what lets a caller union the
///   violations of a whole workbook before it decides — FS-11 §3.3 step 3's "collected and reported
///   together, never just the first".
/// * **`cells[]` non-empty — the evaluating form**, which is §4's `EvaluateExpressions`. The
///   response is a [`wire::MAGIC_VALUES`] payload: one value per requested cell, **positional**,
///   the parsed AST re-anchored per cell by FS-04 §5.1's Δ with wrap. One expression per call, so
///   the ABI is crossed once per batch and never once per cell.
///
/// The two-phase split is therefore the *interior* of this call rather than two exports of its own:
/// [`analyse`] and [`evaluate_cells`] below, with the parse kept between them and addressed by the
/// token the analysis returns ([`wire::EXPR_PREPARED`]), so a rule covering 10,000 cells is parsed
/// once.
///
/// **Status.** `0` on success. [`ERR_REFUSED`] and [`ERR_LIMIT`] are this call's **per-rule
/// refusals** — FS-11 §2.7 (c) rows 3 to 8, which §4 rule 1 turns into a populated
/// `ExpressionRefusal` — and are read before anything else; every other nonzero status is a fault
/// with the detail in [`rendlio_recalc_v1_last_error`], which §2.7 (g) case 2 turns into an
/// `EngineFault` refusal of that one rule. Nothing here is ever an exit code.
///
/// **A refusal out of the ANALYSIS form still writes its payload, and the caller still frees it.**
/// It is the one place in this ABI where `out` is non-empty on a nonzero status, and it is the
/// point of the form: the status says THAT the rule is refused, the payload says every reason it
/// is. §4's `ExpressionRefusalKind` follows from the payload in the order §4 lists the kinds —
/// `parse_status == PARSE_REJECTED` (row 7), then [`wire::FLAG_UNRESOLVED_NAME`] with its name list
/// (row 6), [`wire::FLAG_EXTERNAL_REFERENCE`] (row 3), [`wire::FLAG_ARRAY_LITERAL`] (row 4),
/// [`wire::FLAG_STRUCTURED_REFERENCE`] (row 5), [`wire::FLAG_UNSUPPORTED`] with its list (row 1's
/// forms), then `limits` with its three measurements (row 8) —
/// and `last_error` carries the same reasons as prose. A refusal out of the EVALUATING form writes
/// nothing at all, because a refused rule has no values and FS-04 §5.1 would read one as "this rule
/// does not match this cell".
///
/// # Safety
/// `wb` must be a live handle; `req`/`len` must describe a readable request blob; `out` writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_evaluate_formatting(
    wb: *mut c_void,
    req: *const u8,
    len: usize,
    out: *mut RBuf,
) -> c_int {
    // Prologue inside the guard, body inside a second one — see [`guard`] and
    // [`rendlio_recalc_v1_load_workbook`] for why the two frames are not one.
    guard(None, || {
        if wb.is_null() || req.is_null() || out.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
        let h = &*(wb as *mut WorkbookHandle);
        let slot = h.last_error.clone();
        guard(Some(&slot), || match evaluate_formatting(h, core::slice::from_raw_parts(req, len)) {
            Ok((status, bytes)) => {
                *out = RBuf::from_vec(bytes);
                status
            }
            Err(e) => {
                record(Some(&h.last_error), e.message);
                *out = RBuf::empty();
                e.code
            }
        })
    })
}

/// The request's expression field — [`wire::EXPR_TEXT`] or [`wire::EXPR_PREPARED`].
enum RequestExpression {
    /// A formula to parse. Every analysis a caller has not made yet arrives this way.
    Text(String),
    /// A token an earlier analysis returned, which is this crate's `PreparedExpression.EngineAst`.
    Prepared(usize),
}

fn evaluate_formatting(h: &WorkbookHandle, req: &[u8]) -> Result<(c_int, Vec<u8>), ShimError> {
    let mut r = wire::Reader::new(req);
    r.expect_magic(wire::MAGIC_FORMATTING)?;
    let sheet_index = r.u32()? as usize;
    let anchor_row = r.u32()?;
    let anchor_col = r.u32()?;
    let expression = match r.u8()? {
        wire::EXPR_TEXT => RequestExpression::Text(r.string()?),
        wire::EXPR_PREPARED => RequestExpression::Prepared(r.u32()? as usize),
        other => {
            return Err(ShimError {
                code: ERR_WIRE,
                message: format!("unknown expression kind {other}"),
            })
        }
    };
    let cells = r.u32()?;

    match expression {
        RequestExpression::Text(text) => {
            let p = analyse(h, sheet_index, anchor_row, anchor_col, &text)?;
            if cells == 0 {
                if !r.at_end() {
                    return Err("trailing bytes after the analysis request".into());
                }
                // Registered even when refused, and registered LAST so the id in the response is
                // the index the entry lands at. A refused expression stays addressable on purpose:
                // the caller may ask for its analysis again by token rather than re-sending a text
                // it has already been told the answer for.
                let mut table = h.prepared.lock().map_err(|_| "the prepared table is poisoned")?;
                let id = table.len() as u32;
                let payload = write_analysis(id, &p);
                let status = analysis_status(h, &p);
                table.push(p);
                Ok((status, payload))
            } else {
                Ok((OK, evaluate_cells(h, &p, cells, &mut r)?))
            }
        }
        RequestExpression::Prepared(id) => {
            let table = h.prepared.lock().map_err(|_| "the prepared table is poisoned")?;
            let p = table.get(id).ok_or_else(|| ShimError {
                code: ERR_ARGUMENT,
                message: format!("no expression has been prepared with id {id}"),
            })?;
            // The anchor travels with the token and is checked against it rather than believed.
            // FS-11 §4 rule 2: "An origin was fixed at `PrepareExpression`" — the Δ is measured
            // from THAT origin, so a request that re-anchors a prepared expression by sending a
            // different one is asking for values the FS does not define. Answering it would
            // silently paint the wrong cells; refusing it costs the caller one field it already
            // holds.
            if p.sheet_index != sheet_index
                || p.anchor_row != anchor_row
                || p.anchor_col != anchor_col
            {
                return Err(ShimError {
                    code: ERR_ARGUMENT,
                    message: format!(
                        "expression {id} was prepared at sheet {} R{}C{} and the request anchors \
                         it at sheet {sheet_index} R{anchor_row}C{anchor_col}; the origin is \
                         fixed at analysis",
                        p.sheet_index, p.anchor_row, p.anchor_col
                    ),
                });
            }
            if cells == 0 {
                if !r.at_end() {
                    return Err("trailing bytes after the analysis request".into());
                }
                Ok((analysis_status(h, p), write_analysis(id as u32, p)))
            } else {
                Ok((OK, evaluate_cells(h, p, cells, &mut r)?))
            }
        }
    }
}

/// Parse one expression at its anchor and inspect it once — **without evaluating anything**.
///
/// A parser rejection is recorded as [`PARSE_REJECTED`] rather than returned as an error, because
/// it is one of the rows the analysis form reports rather than a fault: the caller gets the same
/// payload shape whatever the verdict, and [`analysis_status`] turns the verdict into the call's
/// status.
fn analyse(
    h: &WorkbookHandle,
    sheet_index: usize,
    anchor_row: u32,
    anchor_col: u32,
    text: &str,
) -> Result<Prepared, ShimError> {
    if sheet_index >= h.sheet_names.len() {
        return Err("the request names a sheet the workbook does not have".into());
    }

    let mut kept = None;
    let (inspection, parse_status) = match parse_formula(text) {
        // The text as the file holds it: the `=` it goes without is not part of FS-11 §3.2's
        // length. What is over a limit is not walked any further, its tree least of all.
        Ok(ast) => match preflight::inspect(text, &ast) {
            i if i.limits != 0 => (i, PARSE_ACCEPTED),
            _ => {
                let mut written = h.names.write_out(&ast, sheet_index, anchor_row, anchor_col);
                written.tree = reanchor::reanchor(&written.tree, 0, 0);
                written.tree = names::spell(&written.tree, &h.sheet_names);
                let mut i = preflight::inspect(text, &written.tree);
                i.unresolved_names = written.unresolved;
                i.unresolved_names.dedup();
                if !i.unresolved_names.is_empty() {
                    i.flags |= wire::FLAG_UNRESOLVED_NAME;
                }
                if corrections::has_lost_digits(text) {
                    i.unsupported.push("a number of more than 15 digits".to_string());
                }
                if i.limits == 0 {
                    shape::calls(&written.tree, &mut i.calls);
                    if i.refusal().is_none() {
                        match shape::cell_by_cell(&written.tree) {
                            Ok(tree) => {
                                kept = Some((written.tree, corrections::correct(&tree, text)))
                            }
                            Err(what) => i.unsupported.push(what),
                        }
                    }
                }
                if !i.unsupported.is_empty() {
                    i.flags |= wire::FLAG_UNSUPPORTED;
                }
                (i, PARSE_ACCEPTED)
            }
        },
        // A rejection is data, but it is still the reason behind the refusal status, so the
        // message goes into the error slot where `last_error` will find it.
        Err(e) => {
            record(Some(&h.last_error), format!("parse: {e}"));
            let length = text.chars().count();
            (Inspection { length, ..Default::default() }, PARSE_REJECTED)
        }
    };

    // FS-11 §4: a populated `Refusal` means "the other members of the record are unspecified,
    // except `RelativeExtent`, which is `(0, 0, 0, 0)`". A tree is kept exactly when nothing was
    // refused, so the two rules are one expression here rather than two that could disagree.
    let (extent, ast) = kept.map_or_else(Default::default, |(written, given)| {
        (reanchor::relative_extent(&written, anchor_row, anchor_col), Some(given))
    });

    Ok(Prepared {
        sheet_index,
        anchor_row,
        anchor_col,
        ast,
        settled: OnceLock::new(),
        spent: AtomicU64::new(0),
        inspection,
        parse_status,
        extent,
    })
}

/// The analysis form's response — every fact one parse produced, refused or not.
fn write_analysis(id: u32, p: &Prepared) -> Vec<u8> {
    let mut w = wire::Writer::new(wire::MAGIC_PREPARED);
    w.u32(id);
    w.u32(p.inspection.flags);
    w.u32(p.inspection.limits);
    w.u32(p.parse_status);
    w.u32(p.inspection.length as u32);
    w.u32(p.inspection.depth as u32);
    w.u32(p.inspection.max_args as u32);
    w.i32(p.extent.min_row);
    w.i32(p.extent.max_row);
    w.i32(p.extent.min_col);
    w.i32(p.extent.max_col);
    w.u32(p.inspection.functions.len() as u32);
    for f in &p.inspection.functions {
        w.string(f);
    }
    w.u32(p.inspection.excluded.len() as u32);
    for f in &p.inspection.excluded {
        w.string(f);
    }
    w.u32(p.inspection.unresolved_names.len() as u32);
    for (name, _) in &p.inspection.unresolved_names {
        w.string(name);
    }
    for list in [&p.inspection.unsupported, &p.inspection.calls] {
        w.u32(list.len() as u32);
        for said in list {
            w.string(said);
        }
    }
    w.finish()
}

/// The analysis form's STATUS: `OK`, or the per-rule refusal FS-11 §5.2 spells as [`ERR_REFUSED`]
/// or [`ERR_LIMIT`]. The payload is written either way — see the entry point's doc comment.
fn analysis_status(h: &WorkbookHandle, p: &Prepared) -> c_int {
    if p.parse_status == PARSE_REJECTED {
        // §2.7 (c) row 7. The reason is already in the slot, put there by `analyse`.
        return ERR_REFUSED;
    }
    match p.inspection.refusal() {
        Some(refusal) => {
            let e = ShimError::from(refusal);
            record(Some(&h.last_error), e.message);
            e.code
        }
        None => OK,
    }
}

/// The evaluating form's response: one value per requested cell, in request order.
///
/// For every cell the shim re-anchors the parsed AST by FS-04 §5.1's delta — relative parts shift
/// with wrap, `$` parts stay — and evaluates it against the values snapshot with the evaluated cell
/// as the origin, so `ROW()` and `COLUMN()` answer for the formatted cell rather than for the
/// anchor.
///
/// **Nothing that is not a value becomes one.** A refused expression and an engine fault end the
/// call with a status and no payload, because FS-04 §5.1 reads an error operand
/// as "this rule does not match this cell" — so writing one into the covered cells would turn a
/// refusal, or a fault, into a rule that silently matches nothing. FS-11 §2.7 (g) case 2 is
/// explicit that a rule's batches are a unit against a fault: "its values are held until the rule
/// ends, and a fault ends it by discarding all of them".
fn evaluate_cells(
    h: &WorkbookHandle,
    p: &Prepared,
    cells: u32,
    r: &mut wire::Reader<'_>,
) -> Result<Vec<u8>, ShimError> {
    // The refusal is decided once per expression rather than per cell: an expression is refused
    // for every cell it covers or for none of them, and the caller gets a status instead of a
    // buffer.
    if p.parse_status == PARSE_REJECTED {
        return Err(ShimError {
            code: ERR_REFUSED,
            message:
                "the expression was rejected by the parser at analysis; it cannot be evaluated"
                    .to_string(),
        });
    }
    if let Some(refusal) = p.inspection.refusal() {
        return Err(refusal.into());
    }
    // Unreachable in practice: the two refusal branches above cover every case in which `analyse`
    // dropped the AST. Kept as a fault rather than an `unwrap` because a future branch that adds a
    // third refusal reason would otherwise panic here, and the boundary's job is to turn a bug into
    // a status rather than into a crash.
    let ast = p.ast.as_ref().ok_or("a prepared expression with no AST")?;
    let sheet = h
        .sheet_names
        .get(p.sheet_index)
        .ok_or("the prepared expression names a sheet the workbook does not have")?;

    let on = evaluate::Sheet {
        wb: &h.wb,
        sheets: &h.sheet_names,
        number: p.sheet_index,
        book: &h.book,
        dates: h.dates,
        shown: None,
        open: None,
        spent: [&p.spent, &h.spent],
    };
    let ast = p.settled.get_or_init(|| on.settled(ast));

    let mut w = wire::ValueWriter::new();
    for _ in 0..cells {
        let row = r.u32()?;
        let col = r.u32()?;
        let moved =
            (i64::from(row) - i64::from(p.anchor_row), i64::from(col) - i64::from(p.anchor_col));
        let value = on.value(ast, evaluate::At { row, col, moved }).map_err(|why| match why {
            evaluate::Failure::Engine(why) => ShimError {
                code: ERR_ENGINE,
                message: format!("evaluating at {}: {why}", cell_name(sheet, row, col)),
            },
            evaluate::Failure::Unanswered(why) => {
                let at = cell_name(sheet, row, col);
                ShimError { code: ERR_REFUSED, message: format!("{why} ({at})") }
            }
        })?;
        write_value(&mut w, value, sheet, row, col)?;
    }
    if !r.at_end() {
        return Err("trailing bytes after the evaluation request".into());
    }
    Ok(w.finish())
}

/// `Rules!MF3`, as the rest of a report names a cell.
fn cell_name(sheet: &str, row: u32, col: u32) -> String {
    let (mut letters, mut left) = (Vec::new(), col);
    while left > 0 {
        letters.push(char::from(b'A' + ((left - 1) % 26) as u8));
        left = (left - 1) / 26;
    }
    format!("{sheet}!{}{row}", letters.iter().rev().collect::<String>())
}

/// One evaluated cell, onto the wire — the whole of FS-11 §4's `EngineValue` mapping.
fn write_value(
    w: &mut wire::ValueWriter,
    value: LiteralValue,
    sheet: &str,
    row: u32,
    col: u32,
) -> Result<(), ShimError> {
    match value {
        LiteralValue::Number(n) => w.number(n),
        // FS-11 §4's `EngineValue` has ONE numeric kind and the engine returns two, so the
        // normalisation happens here rather than in C# — ADR-019 decision 4, third bullet.
        LiteralValue::Int(i) => w.number(i as f64),
        LiteralValue::Text(s) => w.text(&s),
        LiteralValue::Boolean(b) => w.boolean(b),
        LiteralValue::Empty => w.empty(),
        // An error VALUE is an ordinary result and is the one thing here that legitimately
        // reaches a cell: the engine computed it, and FS-04 §5.1 is entitled to read it.
        LiteralValue::Error(e) => w.error(error_code_of(e.kind), &e.to_string()),
        // A kind this crate does not map. A fault rather than a guess at which of FS-11 §4's
        // five `EngineValue` kinds it resembles — the mapping above is the whole of what the
        // engine's value model and this wire format have agreed on.
        other => {
            return Err(ShimError {
                code: ERR_ENGINE,
                message: format!(
                    "the engine returned a value kind this shim does not map, at {}: {other:?}",
                    cell_name(sheet, row, col)
                ),
            })
        }
    }
    Ok(())
}

#[cfg(test)]
mod calculate_tests;
#[cfg(test)]
mod tests;
