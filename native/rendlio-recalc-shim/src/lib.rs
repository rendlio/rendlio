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
//! | FS | Carried by |
//! |---|---|
//! | FS-11 §5.2 C ABI | the `rendlio_recalc_v1_*` entry points below |
//! | FS-11 §5.4 isolation | the injected clock is the only clock; no filesystem, network or RNG call in this crate |
//! | FS-11 §3.2 structural limits | [`preflight`] — the engine enforces only nesting, and at 72 |
//! | FS-11 §3.4 excluded-by-design | [`preflight::EXCLUDED`], reported at prepare and refused at evaluate |
//! | FS-11 §3.3 "never just the first" | [`preflight::Inspection`] collects every violation in one walk |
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
use std::os::raw::{c_int, c_void};
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::sync::{Arc, Mutex};

use chrono::{DateTime, TimeZone, Utc};
use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};
use formualizer_eval::engine::named_range::{NameScope, NamedDefinition};
use formualizer_eval::engine::DeterministicMode;
use formualizer_eval::interpreter::Interpreter;
use formualizer_eval::timezone::TimeZoneSpec;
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
/// An engine fault — FS-11 §3.7's "engine returns an evaluation fault" row, exit 5.
pub const ERR_ENGINE: c_int = 3;
/// A refusal of the whole call: an excluded-by-design function (FS-11 §3.4, the W6100 path), an
/// external reference (§3.3 step 2, W6101), an unresolvable defined name (W6104) or a formula the
/// engine's parser rejects (W6105). Exit 2, no output document.
///
/// Deliberately NOT a cell-level error value. FS-04 §5.1 reads an error operand as "this rule does
/// not match this cell", so writing `#NAME?` into the covered cells would spell FS-11 §3.3's
/// "refuse the conversion" as "this rule silently matches nothing" — the opposite outcome from the
/// same input.
pub const ERR_REFUSED: c_int = 4;
/// A structural-limit breach — FS-11 §3.2's maxima, W6109, exit 3 (invalid input). A different FS
/// row and a different exit from [`ERR_REFUSED`], so a different status.
pub const ERR_LIMIT: c_int = 5;
/// A panic was caught at the ABI boundary. FS-11 §3.7's fault row, exit 5 — and never an abort,
/// which would take the host process down with no output, no compat report and no exit code.
pub const ERR_PANIC: c_int = 6;

/// The parser accepted the expression. [`wire::MAGIC_PREPARED`]'s rejection word.
pub const PARSE_ACCEPTED: u32 = 0;
/// The engine's parser rejected the expression; the reason is in `last_error`. FS-11 §3.3 step 2's
/// W6105. Reported rather than returned as a status, so one `prepare` pass can measure every rule
/// of a workbook before the caller refuses the conversion.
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
    /// The zero value, and what every faulting call leaves in `*out`: a refusal writes no values.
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
}

pub struct WorkbookHandle {
    wb: Workbook,
    sheet_names: Vec<String>,
    /// Interior mutability because `prepare_expression` takes the handle by shared pointer, as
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
/// Every `extern "C"` function below runs its body inside this. A panic is caught and becomes
/// [`ERR_PANIC`] with the payload as the recorded message — FS-11 §3.7's fault row — because a
/// native library that unwinds into a .NET frame is undefined behaviour and one that aborts takes
/// the CLI down with no output, no compat report and none of §3.7's exit codes. That failure mode
/// is precisely what ADR-019 §Items 4, 5 and 10 disqualified the alternative engine over, and it
/// would be a poor joke to reproduce it here.
///
/// It is also why `native/Cargo.toml`'s release profile does NOT set `panic = "abort"`:
/// `catch_unwind` cannot catch anything under it.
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

// -- C ABI: the function registry -----------------------------------------------------------------

/// Every function name the engine has registered, one `namespace\tname` pair per line, UTF-8,
/// sorted so two calls in one process return byte-identical buffers.
///
/// FS-11 §4 makes this the runtime source of truth that CI asserts is a superset of
/// `spec/recalc-profile-v1.yaml`, so it enumerates the registry rather than echoing a list the
/// shim already knows.
///
/// # Safety
/// `engine` must be a live handle; `out` must be writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_supported_functions(
    engine: *mut c_void,
    out: *mut RBuf,
) -> c_int {
    guard(None, || {
        if engine.is_null() || out.is_null() {
            record(None, "null argument");
            return ERR_ARGUMENT;
        }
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

    let sheet_count = r.u32()? as usize;
    let mut sheet_names = Vec::with_capacity(sheet_count);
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
                    error_kind_from_code(nums[i]),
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
    let name_count = r.u32()?;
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
        let definition = if is_formula {
            let sheet = sheet_names.first().cloned().unwrap_or_else(|| "Sheet1".to_string());
            let value = eval_text(&wb, &sheet, 1, 1, &text)
                .map_err(|e| format!("defined name {name}: {e}"))?;
            NamedDefinition::Literal(value)
        } else {
            match parse_reference_text(&text)? {
                Some(reference) => reference,
                None => {
                    return Err(ShimError {
                        code: ERR_REFUSED,
                        message: format!(
                            "defined name {name} is not a statically resolvable reference"
                        ),
                    })
                }
            }
        };
        wb.engine_mut()
            .define_name(&name, definition, scope)
            .map_err(|err| format!("define_name {name}: {err}"))?;
    }

    if !r.at_end() {
        return Err("trailing bytes after the workbook blob".into());
    }
    Ok(WorkbookHandle {
        wb,
        sheet_names,
        prepared: Mutex::new(Vec::new()),
        last_error: e.last_error.clone(),
    })
}

/// A defined name's reference text, turned into a `NamedDefinition` through the engine's own
/// parser. Rendlio never hand-parses A1 notation — FS-11 §1 constraint 1.
fn parse_reference_text(text: &str) -> Result<Option<NamedDefinition>, String> {
    let body = if text.starts_with('=') { text.to_string() } else { format!("={text}") };
    let ast = formualizer_parse::parse(&body).map_err(|e| format!("{e:?}"))?;
    let ASTNodeType::Reference { reference, .. } = &ast.node_type else {
        return Ok(None);
    };
    // Only the two placement-independent shapes are accepted. FS-11 §3.2 step 3 refuses (W6104) a
    // name that cannot be statically resolved to concrete ranges, and everything else here is
    // exactly that case.
    match reference {
        ReferenceType::Cell { .. } | ReferenceType::Range { .. } => {}
        _ => return Ok(None),
    }
    Ok(Some(NamedDefinition::Formula {
        ast: ast.clone(),
        dependencies: Vec::new(),
        range_deps: Vec::new(),
    }))
}

fn error_kind_from_code(code: f64) -> ExcelErrorKind {
    match code as u32 {
        0 => ExcelErrorKind::Null,
        1 => ExcelErrorKind::Div,
        2 => ExcelErrorKind::Value,
        3 => ExcelErrorKind::Ref,
        4 => ExcelErrorKind::Name,
        5 => ExcelErrorKind::Num,
        _ => ExcelErrorKind::Na,
    }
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
        _ => wire::ERR_OTHER,
    }
}

// -- C ABI: prepare -------------------------------------------------------------------------------

/// Parse one expression at its anchor cell and report everything a preflight needs — **without
/// evaluating anything**.
///
/// Why this is a separate entry point from [`rendlio_recalc_v1_evaluate_expressions`], and not one
/// fused call per rule. FS-11 §3.3 step 3 requires that violations are "collected and reported
/// together — never just the first", and a conversion's violations live across *all* of its rules.
/// Preparing every rule first lets the caller union every function identifier and every flag over
/// the whole workbook (§3.3 step 1), report them in one pass, and refuse the conversion before any
/// value is computed. A fused entry point would stop at the first refused rule and leave the rest
/// unmeasured, so the compat report would name one violation out of five.
///
/// It is additive to ADR-019 §OPEN-E, which grew §5.2 an entry point whose unit is
/// (expression, anchor, cells\[\]); this splits that unit at its own seam — the parse is per rule,
/// the evaluation is per covered cell — and the second half is `evaluate_expressions`.
///
/// A parser rejection is REPORTED (`PARSE_REJECTED` in the response) rather than returned as a
/// status, for the same reason: one bad rule must not end the measurement of the others. Asking to
/// *evaluate* such an expression is what returns [`ERR_REFUSED`].
///
/// # Safety
/// `wb` must be a live handle; `req`/`len` must describe a readable request blob; `out` writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_prepare_expression(
    wb: *mut c_void,
    req: *const u8,
    len: usize,
    out: *mut RBuf,
) -> c_int {
    if wb.is_null() || req.is_null() || out.is_null() {
        record(None, "null argument");
        return ERR_ARGUMENT;
    }
    let h = &*(wb as *mut WorkbookHandle);
    let slot = h.last_error.clone();
    guard(Some(&slot), || match prepare_expression(h, core::slice::from_raw_parts(req, len)) {
        Ok(bytes) => {
            *out = RBuf::from_vec(bytes);
            OK
        }
        Err(e) => {
            record(Some(&h.last_error), e.message);
            *out = RBuf::empty();
            e.code
        }
    })
}

fn prepare_expression(h: &WorkbookHandle, req: &[u8]) -> Result<Vec<u8>, ShimError> {
    let mut r = wire::Reader::new(req);
    r.expect_magic(wire::MAGIC_PREPARE)?;
    let sheet_index = r.u32()? as usize;
    let sheet = h
        .sheet_names
        .get(sheet_index)
        .ok_or("the request names a sheet the workbook does not have")?;
    let anchor_row = r.u32()?;
    let anchor_col = r.u32()?;
    let text = r.string()?;
    if !r.at_end() {
        return Err("trailing bytes after the prepare request".into());
    }

    // The name lookup is scoped to the anchor's sheet, because a sheet-scoped name shadows a
    // workbook-scoped one for references made from that sheet (FS-11 §3.2 step 3).
    let name_is_defined = |name: &str| h.wb.engine().has_name(name, Some(sheet.as_str()));

    let (ast, inspection, parse_status, message) = match formualizer_parse::parse(&text) {
        Ok(ast) => {
            let i = preflight::inspect(&text, &ast, &name_is_defined);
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

    // A rejection is data, but it is still the reason behind the next refusal, so the message goes
    // into the error slot where `last_error` will find it.
    if let Some(m) = message {
        record(Some(&h.last_error), m);
    }

    let mut w = wire::Writer::new(wire::MAGIC_PREPARED);
    let mut prepared = h.prepared.lock().map_err(|_| "the prepared table is poisoned")?;
    let id = prepared.len() as u32;
    w.u32(id);
    w.u32(inspection.flags);
    w.u32(inspection.limits);
    w.u32(parse_status);
    w.u32(inspection.length as u32);
    w.u32(inspection.depth as u32);
    w.u32(inspection.max_args as u32);
    w.u32(inspection.functions.len() as u32);
    for f in &inspection.functions {
        w.string(f);
    }
    w.u32(inspection.excluded.len() as u32);
    for f in &inspection.excluded {
        w.string(f);
    }
    w.u32(inspection.unresolved_names.len() as u32);
    for n in &inspection.unresolved_names {
        w.string(n);
    }

    prepared.push(Prepared { sheet_index, anchor_row, anchor_col, ast, inspection, parse_status });
    Ok(w.finish())
}

// -- C ABI: evaluate ------------------------------------------------------------------------------

/// Evaluate prepared expressions over batches of target cells.
///
/// Each batch names a prepared expression and the cells the rule covers. For every cell the shim
/// re-anchors the parsed AST by FS-04 §5.1's delta — relative parts shift with wrap, `$` parts stay
/// — and evaluates it against the values snapshot with the evaluated cell as the origin, so
/// `ROW()` and `COLUMN()` answer for the formatted cell rather than for the anchor. Results are
/// positional: one value per requested cell, in request order, across all batches.
///
/// An expression whose preparation found a breach is refused for the whole call, with no values
/// written — see [`ERR_REFUSED`] for why that is not a cell error.
///
/// # Safety
/// `wb` must be a live handle; `req`/`len` must describe a readable request blob; `out` writable.
#[no_mangle]
pub unsafe extern "C" fn rendlio_recalc_v1_evaluate_expressions(
    wb: *mut c_void,
    req: *const u8,
    len: usize,
    out: *mut RBuf,
) -> c_int {
    if wb.is_null() || req.is_null() || out.is_null() {
        record(None, "null argument");
        return ERR_ARGUMENT;
    }
    let h = &*(wb as *mut WorkbookHandle);
    let slot = h.last_error.clone();
    guard(Some(&slot), || match evaluate_expressions(h, core::slice::from_raw_parts(req, len)) {
        Ok(bytes) => {
            *out = RBuf::from_vec(bytes);
            OK
        }
        Err(e) => {
            record(Some(&h.last_error), e.message);
            *out = RBuf::empty();
            e.code
        }
    })
}

fn evaluate_expressions(h: &WorkbookHandle, req: &[u8]) -> Result<Vec<u8>, ShimError> {
    let mut r = wire::Reader::new(req);
    r.expect_magic(wire::MAGIC_REQUEST)?;
    let prepared = h.prepared.lock().map_err(|_| "the prepared table is poisoned")?;
    let mut w = wire::ValueWriter::new();
    let batches = r.u32()?;
    for _ in 0..batches {
        let id = r.u32()? as usize;
        let p = prepared.get(id).ok_or_else(|| ShimError {
            code: ERR_ARGUMENT,
            message: format!("no expression has been prepared with id {id}"),
        })?;
        let cells = r.u32()?;

        // The refusal is decided once per expression rather than per cell: an expression is
        // refused for every cell it covers or for none of them, and the caller gets a status
        // instead of a buffer.
        if p.parse_status == PARSE_REJECTED {
            return Err(ShimError {
                code: ERR_REFUSED,
                message: format!(
                    "expression {id} was rejected by the parser at prepare; it cannot be evaluated"
                ),
            });
        }
        if let Some(refusal) = p.inspection.refusal() {
            return Err(refusal.into());
        }
        // Unreachable in practice: the two refusal branches above cover every case in which
        // `prepare_expression` dropped the AST. Kept as a fault rather than an `unwrap` because a
        // future branch that adds a third refusal reason would otherwise panic here, and the
        // boundary's job is to turn a bug into a status rather than into a crash.
        let ast = p.ast.as_ref().ok_or("a prepared expression with no AST")?;
        let sheet = h
            .sheet_names
            .get(p.sheet_index)
            .ok_or("the prepared expression names a sheet the workbook does not have")?;

        for _ in 0..cells {
            let row = r.u32()?;
            let col = r.u32()?;
            let shifted = reanchor::reanchor(
                ast,
                i64::from(row) - i64::from(p.anchor_row),
                i64::from(col) - i64::from(p.anchor_col),
            );
            match eval_ast(&h.wb, sheet, row, col, &shifted) {
                Ok(LiteralValue::Number(n)) => w.number(n),
                // FS-11 §4's `EngineValue` has ONE numeric kind and the engine returns two, so the
                // normalisation happens here rather than in C# — ADR-019 decision 4, third bullet.
                Ok(LiteralValue::Int(i)) => w.number(i as f64),
                Ok(LiteralValue::Text(s)) => w.text(&s),
                Ok(LiteralValue::Boolean(b)) => w.boolean(b),
                Ok(LiteralValue::Empty) => w.empty(),
                Ok(LiteralValue::Error(e)) => w.error(error_code_of(e.kind), &e.to_string()),
                // An array result in a formatting rule is out of scope for profile v1 (FS-11 §3.3
                // step 2's W6103 territory); reported as a value error rather than flattened to
                // its first element, which would be a silent approximation.
                Ok(_) => w.error(wire::ERR_VALUE, "#VALUE!"),
                Err(_) => w.error(wire::ERR_VALUE, "#VALUE!"),
            }
        }
    }
    if !r.at_end() {
        return Err("trailing bytes after the evaluate request".into());
    }
    Ok(w.finish())
}

fn eval_text(
    wb: &Workbook,
    sheet: &str,
    row: u32,
    col: u32,
    text: &str,
) -> Result<LiteralValue, String> {
    let ast = formualizer_parse::parse(text).map_err(|e| format!("parse: {e:?}"))?;
    let inspection =
        preflight::inspect(text, &ast, &|name| wb.engine().has_name(name, Some(sheet)));
    if let Some(r) = inspection.refusal() {
        return Err(r.to_string());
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
