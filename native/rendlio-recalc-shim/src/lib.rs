//! `rendlio-recalc-shim` — FS-11 §5.1's thin Rust crate over the external formula engine, and the
//! only thing in this repository that links it.
//!
//! The engine is Formualizer, pinned at `v0.9.3`
//! (`docs/adr/019-external-formula-engine-formatting-evaluation.md`). Swapping engines is a shim
//! rebuild; the C# side does not change. What this crate exports is the C ABI FS-11 §5.2 fixes,
//! versioned `rendlio_recalc_v1_*`.
//!
//! **Scope.** This crate serves FS-11 §2.7's conditional-formatting evaluation, and it exports the
//! entry points that unit needs. §5.2's `parse` / `dependencies` / `evaluate` trio, whose unit is a
//! print closure, belongs to the M4 `--recalculate=strict-v1` programme and is deliberately not
//! exported yet — an absence rather than an oversight. `evaluate` keeps its closure unit for that
//! programme, and a later shim that exports both serves both scopes (ADR-019 §OPEN-E, third
//! reason).
//!
//! **One entry point, two forms.** FS-11 §5.2 gives this scope exactly one evaluating export —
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
//! | FS-11 §1 constraint 1 | [`reanchor`] walks the AST; no formula text is ever rewritten |
//! | FS-11 §1 constraint 2 | [`rendlio_recalc_v1_load_workbook`] takes VALUES only; no formula is ever ingested |
//! | FS-11 §3.7 | every fault is a nonzero status plus [`rendlio_recalc_v1_last_error`]; a panic is caught at the boundary and becomes one |
//! | FS-04 §5.1 | [`reanchor::reanchor`], wrap included |
//! | FS-11 OPEN-1 | [`wire`], the columnar format ADR-019 decision 5 measured |
//!
//! **Thread safety.** One engine handle per conversion, and a handle is used from one thread at a
//! time. There are no shared mutable statics except the thread-local bootstrap error slot below,
//! which exists only for faults raised before an engine handle is available and is per-thread by
//! construction. Two engine handles never share state: each owns its own workbook, its own
//! evaluation config and its own error slot, so two conversions running side by side cannot
//! observe each other. Nothing here takes a process-wide lock, and the engine's own function
//! registry is read-only once initialised.

pub mod preflight;
pub mod reanchor;
pub mod wire;

use std::cell::RefCell;
use std::collections::BTreeSet;
use std::os::raw::{c_int, c_void};
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::sync::{Arc, Mutex};

use chrono::{DateTime, TimeZone, Utc};
use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};
use formualizer_eval::engine::named_range::{NameScope, NamedDefinition};
use formualizer_eval::engine::DeterministicMode;
use formualizer_eval::interpreter::Interpreter;
use formualizer_eval::timezone::TimeZoneSpec;
use formualizer_eval::SheetId;
use formualizer_parse::parser::{ASTNode, ASTNodeType, ReferenceType};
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
/// case 2's per-rule `EngineFault` refusal and never an exit code; out of strict-v1's `evaluate` it
/// is §3.7's exit 5.
pub const ERR_ENGINE: c_int = 3;
/// A **per-rule refusal**, not a fault: an excluded-by-design function (FS-11 §3.4, the W6100
/// path), an external reference (§2.7 (c) row 3, W6101), an array formula (row 4), a structured
/// table reference (row 5), an unresolvable defined name (row 6, W6104) or a formula the engine's
/// parser rejects (row 7, W6105).
///
/// FS-11 §5.2 reads this status and [`ERR_LIMIT`] "before anything else": in the formatting scope
/// the adapter turns them into §4's populated `ExpressionRefusal` and goes on to the next rule,
/// which is the ordinary outcome of a call rather than an error. (In strict-v1's scope the same
/// content refuses the conversion with exit 2; that is §3.3's reading of it and not this one.)
///
/// Deliberately NOT a cell-level error value. FS-04 §5.1 reads an error operand as "this rule does
/// not match this cell", so writing `#NAME?` into the covered cells would spell a refused rule as
/// one that silently matches nothing — the opposite outcome from the same input.
pub const ERR_REFUSED: c_int = 4;
/// A structural-limit breach — FS-11 §3.2's maxima, §2.7 (c) row 8, W6109. A different FS row from
/// [`ERR_REFUSED`] and, in strict-v1's scope, a different exit (3, invalid input), so a different
/// status; in the formatting scope it is the same kind of per-rule refusal.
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
type ErrorSlot = Arc<Mutex<String>>;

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
    ast: Option<ASTNode>,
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
    /// Every SHEET-scoped defined name the workbook declares, modelled or not, keyed as the engine
    /// keys one: the sheet's id and the folded identifier. [`name_resolves`] reads it, and says why
    /// a declaration rather than a registration is what shadows.
    declared_on_sheet: BTreeSet<(SheetId, String)>,
    /// Interior mutability because the analysis form takes the handle by shared pointer, as
    /// every entry point does. A `Mutex` rather than a `RefCell` so that a caller which does hand
    /// one handle between threads cannot trip a non-atomic borrow counter.
    prepared: Mutex<Vec<Prepared>>,
    last_error: ErrorSlot,
}

thread_local! {
    /// Errors raised before an engine handle exists — a malformed options blob, or a null handle
    /// on a call that therefore has no slot to write into. Per-thread by construction, which is
    /// why it is the one static this crate keeps.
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
struct ShimError {
    code: c_int,
    message: String,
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
                .map(|(ns, name, _)| format!("{ns}\t{name}"))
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

fn load_workbook(e: &Engine, blob: &[u8]) -> Result<WorkbookHandle, ShimError> {
    let mut r = wire::Reader::new(blob);
    r.expect_magic(wire::MAGIC_WORKBOOK)?;

    let date_system = match r.u8()? {
        wire::DATE_SYSTEM_1900 => DateSystem::Excel1900,
        wire::DATE_SYSTEM_1904 => DateSystem::Excel1904,
        other => {
            return Err(ShimError {
                code: ERR_WIRE,
                message: format!("unknown date system {other}"),
            })
        }
    };

    // The clock and the date system are set at CONSTRUCTION rather than after it. The date system
    // decides what serial `TODAY()` answers with, and `DeterministicMode` is the only clock the
    // engine has at all — `system-clock` is compiled out (ADR-019 decision 3), so there is no
    // ambient time for an unset field to fall back to.
    let mut config = WorkbookConfig::interactive();
    config.eval.date_system = date_system;
    config.eval.deterministic_mode = DeterministicMode::Enabled {
        timestamp_utc: e.opts.reference_instant,
        timezone: TimeZoneSpec::Utc,
    };
    let mut wb = Workbook::new_with_config(config);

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
    let mut sheet_names = Vec::new();
    let mut unmodelled: Vec<String> = Vec::new();
    for _ in 0..sheet_count {
        let name = r.string()?;
        wb.add_sheet(&name).ok();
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
                wire::KIND_NUMBER => LiteralValue::Number(nums[i]),
                wire::KIND_TEXT => LiteralValue::Text(text()?.to_owned()),
                wire::KIND_BOOL_TRUE => LiteralValue::Boolean(true),
                wire::KIND_BOOL_FALSE => LiteralValue::Boolean(false),
                wire::KIND_EMPTY => continue, // an empty cell is an absent cell
                wire::KIND_ERROR => LiteralValue::Error(formualizer_common::ExcelError::new(
                    error_kind_from_code(nums[i])?,
                )),
                other => {
                    return Err(ShimError {
                        code: ERR_WIRE,
                        message: format!("unknown cell kind {other}"),
                    })
                }
            };
            wb.set_value(&name, row, col, value)
                .map_err(|err| format!("set_value at {name}!R{row}C{col}: {err}"))?;
        }
        sheet_names.push(name);
    }

    // Defined names. A name whose text is a FORMULA is not registered as `NamedDefinition::Formula`:
    // the ad-hoc `Interpreter` path does not resolve that variant, so the shim evaluates the name's
    // own text once here, against the same frozen clock, and registers the result as a literal.
    // ADR-019 decision 4, fourth bullet — the measured remedy, not a guess.
    //
    // Every name is READ before any is registered. Which names a sheet declares decides what a name
    // read from that sheet denotes (`name_resolves`), and the formula route reads names while the
    // loop below is still registering them: a formula-valued name declared ahead of a sheet-scoped
    // name it reads must still find that name declared. Grown rather than sized from the count,
    // for the reason `sheet_names` is.
    let name_count = r.u32()?;
    let mut names = Vec::new();
    for _ in 0..name_count {
        let name = r.string()?;
        let scope = r.u32()?;
        let is_formula = r.u8()? == 1;
        let text = r.string()?;
        let scope = if scope == wire::SCOPE_WORKBOOK {
            NameScope::Workbook
        } else {
            let sheet = sheet_names.get(scope as usize).ok_or_else(|| {
                format!("defined name {name} scopes a sheet the workbook does not have")
            })?;
            NameScope::Sheet(
                wb.engine().sheet_id(sheet).ok_or_else(|| format!("unknown sheet {sheet}"))?,
            )
        };
        names.push((name, scope, is_formula, text));
    }
    let declared_on_sheet: BTreeSet<(SheetId, String)> = names
        .iter()
        .filter_map(|(name, scope, ..)| match scope {
            NameScope::Sheet(id) => Some((*id, name.to_lowercase())),
            NameScope::Workbook => None,
        })
        .collect();
    for (name, scope, is_formula, text) in names {
        // A name this shim cannot MODEL is skipped, never fatal — FS-11 §2.7 (c) row 6: "an
        // unresolvable name is a refusal of every rule that reads it", and that row says in terms
        // that a refusal is of "that rule — never the conversion, and never another rule".
        //
        // Skipping is not a workaround for the failure; it is how the refusal is delivered. An
        // unregistered name makes `analyse`'s `name_is_defined` answer false, which puts it in the
        // inspection's `unresolved_names`, which `Inspection::refusal` turns into `ERR_REFUSED`
        // carrying the identifier — for the rules that READ it, and no others. A sheet-scoped one
        // answers false on its sheet even where a workbook-scoped name of the same identifier is
        // registered, because the sheet still declares it: see `name_resolves`.
        //
        // It is reachable and this round widened it: `parse_reference_text` accepts only `Cell`
        // and `Range`, so a 3-D (`Sheet1:Sheet3!$A$1`) or multi-area name is `Ok(None)`; and
        // `eval_text` now consults a preflight that refuses array constants and structured
        // references, so `Thresholds = {10,20,30}` — an ordinary Excel feature — began failing
        // here. Fatal, that is a workbook whose 40 unrelated cfRules all come back `EngineFault`
        // and a page that loses every conditional format Excel paints.
        //
        // WIRE faults above stay fatal, and the line is deliberate: a scope naming a sheet that
        // does not exist, bad UTF-8, a truncated record — those are a corrupt blob, not a name the
        // engine's model cannot hold.
        let definition = if is_formula {
            let sheet = sheet_names.first().cloned().unwrap_or_else(|| "Sheet1".to_string());
            match eval_text(&wb, &declared_on_sheet, &sheet, 1, 1, &text) {
                Ok(value) => NamedDefinition::Literal(value),
                Err(e) => {
                    unmodelled.push(format!("{name} ({e})"));
                    continue;
                }
            }
        } else {
            match parse_reference_text(&wb, &text) {
                Ok(Some(reference)) => reference,
                Ok(None) => {
                    unmodelled
                        .push(format!("{name} (not a statically resolvable reference: {text})"));
                    continue;
                }
                Err(e) => {
                    unmodelled.push(format!("{name} ({e})"));
                    continue;
                }
            }
        };
        if let Err(err) = wb.engine_mut().define_name(&name, definition, scope) {
            unmodelled.push(format!("{name} (define_name: {err})"));
        }
    }

    // "Sent but not modellable" kept distinguishable from "never sent". The workbook's slot is the
    // engine's own (`WorkbookHandle.last_error` clones it), so this is readable through
    // `rendlio_recalc_v1_last_error` after a load that SUCCEEDED — which is the only time the
    // question is interesting, since a failed load has a fault message of its own to carry.
    if !unmodelled.is_empty() {
        record(
            Some(&e.last_error),
            format!(
                "load_workbook: {} defined name(s) were not modelled and every rule that reads one \
                 will be refused (FS-11 §2.7 (c) row 6): {}",
                unmodelled.len(),
                unmodelled.join("; ")
            ),
        );
    }

    if !r.at_end() {
        return Err("trailing bytes after the workbook blob".into());
    }
    Ok(WorkbookHandle {
        wb,
        sheet_names,
        declared_on_sheet,
        prepared: Mutex::new(Vec::new()),
        last_error: e.last_error.clone(),
    })
}

/// A defined name's reference text, turned into a `NamedDefinition` through the engine's own
/// parser. Rendlio never hand-parses A1 notation — FS-11 §1 constraint 1.
///
/// **`Cell` and `Range` rather than `Formula`, and that is the whole of RE-1461.** This function
/// answered `NamedDefinition::Formula { ast }` for every shape it accepted, which is the variant
/// the doc comment on the caller's *other* branch already says the ad-hoc `Interpreter` path does
/// not resolve: the engine's only route for it reads a **computed** value off the name's vertex
/// (`resolve_range_view`'s `NamedDefinition::Formula` arm), and this shim recalculates nothing, so
/// the vertex never holds one. **Measured, in the pinned image, over eight shapes** — absolute and
/// relative, cell and range, sheet- and workbook-scoped, with and without a sheet prefix: all
/// eight passed the preflight with no unresolved name, and a direct read of each then died at
/// evaluation with `#NAME?: Undefined name: …` (an aggregate such as `SUM` over one answered a
/// `#NAME?` *value* instead — no fault and no refusal, a rule silently matching nothing). `Cell`
/// and `Range` are resolved directly from the sheet store by the same interpreter, so the fix is
/// the variant and not the route.
///
/// **Only the fully-absolute shapes are accepted, and the relative ones are refused rather than
/// guessed at.** `NamedDefinition::Cell` holds one fixed address. A name whose text carries a
/// relative component — `'Project schedule'!$E1`, which is the technique the Vertex42 Gantt draws
/// its bars with — denotes a different address per referencing cell under one reading and the
/// address as written under the other, and which holds is stated by no normative source in this
/// tree. Registering either would paint the wrong rows if it is the wrong one; inferring the
/// convention is what CONTRIBUTING.md's never-guess rule forbids. So it goes out through the caller's
/// `unmodelled` path, which is FS-11 §2.7 (c) row 6's per-rule refusal — the rules that read it are
/// refused by name and the rest of the sheet is untouched — and **FS-11 OPEN-22** carries the
/// oracle question that would let it be modelled. `eval_text` refuses the same thing on the
/// formula route.
///
/// **A range's corners are ordered here**, because FS-01 §4.6 orders them ("the area as a
/// `CellRange` whose corners are ordered") and the text this receives is not: `Sheet1!$C$11:$B$11`
/// is B11:C11 by the managed grammar, and the engine reads a range whose start lies past its end as
/// holding no cells at all — `SUM`, `COUNT` and `ROWS` all 0, silently.
///
/// Everything else stays `Ok(None)` for the reason it always did: a 3-D or multi-area name, an
/// open-ended range (`Sheet1!$A:$A`, whose corner has no row), a name with no sheet prefix, and a
/// name whose sheet the workbook does not have are none of them statically resolvable to the
/// concrete `CellRef` this variant needs.
fn parse_reference_text(wb: &Workbook, text: &str) -> Result<Option<NamedDefinition>, String> {
    let body = if text.starts_with('=') { text.to_string() } else { format!("={text}") };
    let ast = formualizer_parse::parse(&body).map_err(|e| format!("{e:?}"))?;
    let ASTNodeType::Reference { reference, .. } = &ast.node_type else {
        return Ok(None);
    };
    // A name's own text names its sheet; the referencing cell's sheet is not a substitute, because
    // a workbook-scoped name is read from every sheet and would then denote a different range on
    // each. FS-01 §4.6's grammar requires the prefix as well.
    let cell_ref = |sheet: &Option<String>, row: u32, col: u32| {
        let sheet = sheet.as_deref()?;
        let id = wb.engine().sheet_id(sheet)?;
        Some(formualizer_eval::CellRef::new(
            id,
            formualizer_eval::Coord::from_excel(row, col, true, true),
        ))
    };
    Ok(match reference {
        ReferenceType::Cell { sheet, row, col, row_abs: true, col_abs: true } => {
            cell_ref(sheet, *row, *col).map(NamedDefinition::Cell)
        }
        ReferenceType::Range {
            sheet,
            start_row: Some(start_row),
            start_col: Some(start_col),
            end_row: Some(end_row),
            end_col: Some(end_col),
            start_row_abs: true,
            start_col_abs: true,
            end_row_abs: true,
            end_col_abs: true,
        } => {
            let (top, bottom) = ((*start_row).min(*end_row), (*start_row).max(*end_row));
            let (left, right) = ((*start_col).min(*end_col), (*start_col).max(*end_col));
            match (cell_ref(sheet, top, left), cell_ref(sheet, bottom, right)) {
                (Some(start), Some(end)) => {
                    Some(NamedDefinition::Range(formualizer_eval::RangeRef::new(start, end)))
                }
                _ => None,
            }
        }
        _ => None,
    })
}

/// One wire error code, as the engine kind it names — or a fault.
///
/// **The unknown arm is a fault, like every other unknown discriminant this decoder reads**
/// (`unknown date system`, `unknown cell kind`, `unknown expression kind`). It answered `#N/A`
/// until this round, which is the silent approximation CONTRIBUTING.md bans: a cached `#SPILL!` encoded
/// by ordinal arrived as `#N/A`, and a rule reading `=ISNA($A1)` over that column then matched
/// every spilled cell with nothing anywhere recording that a value had been substituted.
///
/// The codes this accepts are [`wire`]'s nine, and the five FS-01 §4.3 kinds the engine cannot
/// represent land here by construction rather than by accident — see that module's table.
fn error_kind_from_code(code: f64) -> Result<ExcelErrorKind, ShimError> {
    Ok(match code as u32 {
        0 => ExcelErrorKind::Null,
        1 => ExcelErrorKind::Div,
        2 => ExcelErrorKind::Value,
        3 => ExcelErrorKind::Ref,
        4 => ExcelErrorKind::Name,
        5 => ExcelErrorKind::Num,
        6 => ExcelErrorKind::Na,
        8 => ExcelErrorKind::Spill,
        9 => ExcelErrorKind::Calc,
        _ => {
            return Err(ShimError {
                code: ERR_WIRE,
                message: format!(
                    "unknown error kind {code}; the engine's value model carries FS-01 §4.3's \
                     ordinals 0-6, 8 and 9, and a cell holding any other kind is a fault here \
                     rather than a substituted value"
                ),
            })
        }
    })
}

fn error_code_of(kind: ExcelErrorKind) -> f64 {
    match kind {
        ExcelErrorKind::Null => wire::ERR_NULL,
        ExcelErrorKind::Div => wire::ERR_DIV0,
        ExcelErrorKind::Value => wire::ERR_VALUE,
        ExcelErrorKind::Ref => wire::ERR_REF,
        ExcelErrorKind::Name => wire::ERR_NAME,
        ExcelErrorKind::Num => wire::ERR_NUM,
        ExcelErrorKind::Na => wire::ERR_NA,
        ExcelErrorKind::Spill => wire::ERR_SPILL,
        ExcelErrorKind::Calc => wire::ERR_CALC,
        // `Error`, `NImpl`, `Circ` and `Cancelled` — the engine kinds FS-01 §4.3 does not name.
        // 255 rather than a guessed ordinal, with the error's own text beside it on the wire.
        _ => wire::ERR_OTHER,
    }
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
/// [`wire::FLAG_STRUCTURED_REFERENCE`] (row 5), then `limits` with its three measurements (row 8) —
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
    let sheet = h
        .sheet_names
        .get(sheet_index)
        .ok_or("the request names a sheet the workbook does not have")?;

    // The name lookup is scoped to the anchor's sheet, because a sheet-scoped name shadows a
    // workbook-scoped one for references made from that sheet (FS-11 §3.2 step 3).
    let name_is_defined = |name: &str| name_resolves(&h.wb, &h.declared_on_sheet, sheet, name);

    let (ast, inspection, parse_status, message) = match formualizer_parse::parse(text) {
        Ok(ast) => {
            let i = preflight::inspect(text, &ast, &name_is_defined);
            // An expression the inspection already refuses can never be evaluated, so its AST is
            // dropped here rather than held for the life of the workbook handle. That is not only
            // memory: the tree of a refused expression is the one most likely to be pathological
            // (FS-12's threat model input is a legal `.xlsx` with one enormous formula), and the
            // shortest time to hold one is none at all.
            let keep = i.refusal().is_none();
            (keep.then_some(ast), i, PARSE_ACCEPTED, None)
        }
        Err(e) => (
            None,
            Inspection { length: text.chars().count(), ..Default::default() },
            PARSE_REJECTED,
            Some(format!("parse: {e:?}")),
        ),
    };

    // A rejection is data, but it is still the reason behind the refusal status, so the message
    // goes into the error slot where `last_error` will find it.
    if let Some(m) = message {
        record(Some(&h.last_error), m);
    }

    // FS-11 §4: a populated `Refusal` means "the other members of the record are unspecified,
    // except `RelativeExtent`, which is `(0, 0, 0, 0)`". `ast` is `Some` exactly when nothing was
    // refused — that is what `keep` above decides — so the two rules are one expression here
    // rather than two that could disagree.
    let extent = ast
        .as_ref()
        .map(|a| reanchor::relative_extent(a, anchor_row, anchor_col))
        .unwrap_or_default();

    Ok(Prepared { sheet_index, anchor_row, anchor_col, ast, inspection, parse_status, extent })
}

/// Whether `name`, read from `sheet`, denotes a definition the engine holds. This is the one name
/// lookup both routes make — [`analyse`] for a rule, [`eval_text`] for a formula-valued name — so
/// the two cannot disagree about what a name denotes.
///
/// **A sheet-scoped name shadows because its sheet declares it, not because this shim could model
/// it.** FS-11 §3.2 step 3: "sheet-scoped names shadow workbook-scoped names for references made
/// from that sheet". The engine applies that rule over the names it HOLDS, and a name the shim
/// refused is declared but not held. The engine's lookup falls through to the workbook scope when
/// the sheet holds nothing, so it lands on a workbook-scoped name of the same identifier. A rule on
/// that sheet would then answer from a name its reference does not denote, with no refusal and no
/// fault, while `load_workbook`'s note says every rule reading the name is refused. So a
/// workbook-scoped answer is taken only for a name the reader's sheet does not declare. Otherwise
/// the reader is refused by name: FS-11 OPEN-5's fallback, "a resolution this document cannot
/// justify refuses the rule per §2.7 (c) row 6 rather than guessing a binding".
///
/// `to_lowercase` is the engine's own key for a name (`formualizer-eval`'s `normalize_name_key`)
/// while `case_sensitive_names` is off, which is its default and this shim's setting. So a reader
/// that spells the name in another case is shadowed exactly where the engine would have found it.
fn name_resolves(
    wb: &Workbook,
    declared_on_sheet: &BTreeSet<(SheetId, String)>,
    sheet: &str,
    name: &str,
) -> bool {
    let Some(id) = wb.engine().sheet_id(sheet) else {
        return false;
    };
    wb.engine().resolve_name_entry(name, id).is_some_and(|entry| {
        entry.scope == NameScope::Sheet(id)
            || !declared_on_sheet.contains(&(id, name.to_lowercase()))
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
    for n in &p.inspection.unresolved_names {
        w.string(n);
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
/// **Nothing that is not a value becomes one.** A refused expression, an array result and an engine
/// fault all end the call with a status and no payload, because FS-04 §5.1 reads an error operand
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

    let mut w = wire::ValueWriter::new();
    for _ in 0..cells {
        let row = r.u32()?;
        let col = r.u32()?;
        let shifted = reanchor::reanchor(
            ast,
            i64::from(row) - i64::from(p.anchor_row),
            i64::from(col) - i64::from(p.anchor_col),
        );
        write_value(&mut w, eval_ast(&h.wb, sheet, row, col, &shifted), sheet, row, col)?;
    }
    if !r.at_end() {
        return Err("trailing bytes after the evaluation request".into());
    }
    Ok(w.finish())
}

/// One evaluated cell, onto the wire — the whole of FS-11 §4's `EngineValue` mapping, and the
/// three outcomes that are **not** values.
///
/// A free function rather than five lines inside the loop above because these five arms are where
/// the FS is most easily betrayed and the only ones `crate::tests` can drive without an engine that
/// obliges by faulting on cue: two of them were `w.error(ERR_VALUE, "#VALUE!")` until this round,
/// which spelled a fault and a refusal as the one thing FS-04 §5.1 reads as "this rule does not
/// match this cell".
fn write_value(
    w: &mut wire::ValueWriter,
    value: Result<LiteralValue, String>,
    sheet: &str,
    row: u32,
    col: u32,
) -> Result<(), ShimError> {
    match value {
        Ok(LiteralValue::Number(n)) => w.number(n),
        // FS-11 §4's `EngineValue` has ONE numeric kind and the engine returns two, so the
        // normalisation happens here rather than in C# — ADR-019 decision 4, third bullet.
        Ok(LiteralValue::Int(i)) => w.number(i as f64),
        Ok(LiteralValue::Text(s)) => w.text(&s),
        Ok(LiteralValue::Boolean(b)) => w.boolean(b),
        Ok(LiteralValue::Empty) => w.empty(),
        // An error VALUE is an ordinary result and is the one thing here that legitimately
        // reaches a cell: the engine computed it, and FS-04 §5.1 is entitled to read it.
        Ok(LiteralValue::Error(e)) => w.error(error_code_of(e.kind), &e.to_string()),
        // An array result is FS-11 §2.7 (c) row 4 — the half of "any array formula" that no
        // parse can see — so it is that row's refusal and not a `#VALUE!` in every covered
        // cell. Flattening it to its first element would be the silent approximation CONTRIBUTING.md
        // bans; spelling it as a cell error would be the silently MATCHLESS rule §5.2's status
        // pair exists to prevent.
        Ok(LiteralValue::Array(_)) => {
            return Err(ShimError {
                code: ERR_REFUSED,
                message: format!(
                    "the expression produced an array result at {sheet}!R{row}C{col}; FS-11 \
                     §2.7 (c) row 4 refuses an array formula, and a refusal is never a cell \
                     value"
                ),
            })
        }
        // A kind this crate does not map. A fault rather than a guess at which of FS-11 §4's
        // five `EngineValue` kinds it resembles — the mapping above is the whole of what the
        // engine's value model and this wire format have agreed on.
        Ok(other) => {
            return Err(ShimError {
                code: ERR_ENGINE,
                message: format!(
                    "the engine returned a value kind this shim does not map, at \
                     {sheet}!R{row}C{col}: {other:?}"
                ),
            })
        }
        // An engine evaluation fault. FS-11 §5.2: "a fault from `…_evaluate_formatting` maps
        // to §2.7 (g) case 2's per-rule refusal (`EngineFault`)" — so it is [`ERR_ENGINE`]
        // with the engine's own message, naming the cell it happened at, and never a value.
        Err(message) => {
            return Err(ShimError {
                code: ERR_ENGINE,
                message: format!("evaluating at {sheet}!R{row}C{col}: {message}"),
            })
        }
    }
    Ok(())
}

/// A formula-valued defined name's text, evaluated once at `sheet`!R`row`C`col` — the whole of
/// `load_workbook`'s formula route, which is the one caller this has.
///
/// **A text whose value depends on the cell it is read from is refused here, not evaluated.** The
/// one cell this evaluates at is no reader's, so whatever such a text answers is the answer for
/// that cell and is then registered as the name's value for every reader: `=Sheet1!$C11*1` read
/// from row 12 answered C11, and `=ROW()` answered 1 from anywhere, both silently. That is FS-11
/// **OPEN-22**'s question — what a name's position-dependent part is anchored at — and the
/// reference route already refuses it rather than guessing; this is the same refusal on the route
/// that a text FS-01 §4.6's grammar rejects arrives by. [`Inspection::position_dependent`] says
/// what counts, and the error goes into the caller's not-modelled note, where FS-11 §2.7 (c) row 6
/// refuses the rules that read the name and no others.
fn eval_text(
    wb: &Workbook,
    declared_on_sheet: &BTreeSet<(SheetId, String)>,
    sheet: &str,
    row: u32,
    col: u32,
    text: &str,
) -> Result<LiteralValue, String> {
    let ast = formualizer_parse::parse(text).map_err(|e| format!("parse: {e:?}"))?;
    let inspection =
        preflight::inspect(text, &ast, &|name| name_resolves(wb, declared_on_sheet, sheet, name));
    if let Some(r) = inspection.refusal() {
        return Err(r.to_string());
    }
    if !inspection.position_dependent.is_empty() {
        return Err(format!(
            "its value depends on the cell that reads it ({}), and what that is anchored at is \
             FS-11 OPEN-22",
            inspection.position_dependent.join(", ")
        ));
    }
    eval_ast(wb, sheet, row, col, &ast)
}

fn eval_ast(
    wb: &Workbook,
    sheet: &str,
    row: u32,
    col: u32,
    ast: &ASTNode,
) -> Result<LiteralValue, String> {
    let id = wb.engine().sheet_id(sheet).ok_or_else(|| format!("unknown sheet {sheet}"))?;
    let cell = formualizer_eval::CellRef::new(
        id,
        formualizer_eval::Coord::from_excel(row, col, true, true),
    );
    // `Interpreter::new_with_cell` is what makes ROW()/COLUMN() answer for the EVALUATED cell
    // rather than for the anchor, and it WRITES NOTHING: the model is not mutated, which is
    // ADR-019's item 3 and the reason the engine choice went the way it did.
    let interp = Interpreter::new_with_cell(wb.engine(), sheet, cell);
    interp.evaluate_ast(ast).map(|v| v.into_literal()).map_err(|e| format!("eval: {e}"))
}

#[cfg(test)]
mod tests;
