//! The columnar wire format FS-11 OPEN-1 resolves to — ADR-019 decision 5.
//!
//! Three planes per value payload — a kind byte, an `f64` little-endian word, and a pooled UTF-8
//! string plane addressed by `u32` offsets — plus a sparse address plane. Measured against UTF-8
//! JSON on a 200,000-cell snapshot in the unpublished discovery note RE-1153-engine-spike item 9:
//! 2,755,507 bytes against 3,893,657, and a 9-17 ms round trip against 623-742 ms.
//!
//! Every integer is little-endian. Reads are bounds-checked and return `Err`; a malformed blob is
//! a fault (FS-11 §3.7), never a panic across the ABI boundary and never an out-of-bounds read.

/// `create`'s options blob.
pub const MAGIC_OPTIONS: u32 = 0x3152_524f; // "RRO1"
/// `load_workbook`'s values-only snapshot.
pub const MAGIC_WORKBOOK: u32 = 0x3257_5252; // "RRW2"
/// `evaluate_formatting`'s request — **one** magic, because FS-11 §5.2 gives the formatting scope
/// one entry point and the request's cell list, not its magic, selects between the two forms.
pub const MAGIC_FORMATTING: u32 = 0x3146_5252; // "RRF1"
/// `evaluate_formatting`'s ANALYSIS response — the form whose request carries no cells.
pub const MAGIC_PREPARED: u32 = 0x3244_5252; // "RRD2"
/// The value plane the EVALUATING form answers with.
pub const MAGIC_VALUES: u32 = 0x3156_5252; // "RRV1"
/// `engine_info`'s response.
pub const MAGIC_ENGINE_INFO: u32 = 0x3149_5252; // "RRI1"
pub const MAGIC_FORMULAS: u32 = 0x3143_5252; // "RRC1"
pub const MAGIC_FACTS: u32 = 0x3147_5252; // "RRG1"
pub const MAGIC_RESULTS: u32 = 0x3152_5252; // "RRR1"
/// The texts `calculate` asked for: a count, then for each [`TEXT_WRITTEN`] and the text, or one byte.
pub const MAGIC_TEXTS: u32 = 0x3154_5252; // "RRT1"

/// What a text is asked of: a number or another text.
pub const TEXT_OF_NUMBER: u8 = 0;
pub const TEXT_OF_TEXT: u8 = 1;
/// The answer: a text, `#VALUE!`, or none.
pub const TEXT_WRITTEN: u8 = 0;
pub const TEXT_IS_ERROR: u8 = 1;
pub const TEXT_UNKNOWN: u8 = 2;

// -- `evaluate_formatting`'s expression field ---------------------------------------------------
//
// FS-11 §5.2 fixes the request as `(expression, anchor, cells[])` and says of the evaluating form
// that "what [it] carries is what the analysis returned — `PreparedExpression.EngineAst`", leaving
// it to the shim whether it keeps its own parse between the two forms or rebuilds it. This crate
// keeps it, so the `EngineAst` the managed side round-trips is the `u32` an analysis hands back —
// an opaque token by contract, and an index into the workbook handle's prepared table in fact.
// Both spellings are accepted in both forms: the analysis form re-reports a token it is given
// without re-parsing, and the evaluating form parses a text it is given without registering it.

/// The expression field is the formula text, length-prefixed UTF-8.
pub const EXPR_TEXT: u8 = 0;
/// The expression field is a `u32` token a previous analysis returned.
pub const EXPR_PREPARED: u8 = 1;

pub const KIND_NUMBER: u8 = 0;
pub const KIND_TEXT: u8 = 1;
pub const KIND_BOOL_TRUE: u8 = 2;
pub const KIND_BOOL_FALSE: u8 = 3;
pub const KIND_EMPTY: u8 = 4;
pub const KIND_ERROR: u8 = 5;

/// Error-kind codes on the wire. Each one **is** the ordinal of the matching `CellError` member in
/// `src/Rendlio.Model/CellValue.cs` (FS-01 §4.3's list), so the managed side needs no table.
///
/// The engine has a kind of its own for nine of them. The other six — ordinals 7 and 10 to 13, and
/// 14 for a literal FS-01 does not know — go into its general `Error`, and come back as
/// [`ERR_NAMELESS`]. A rule sees no difference: to `ISERROR`, `IFERROR` and the operators an error
/// is an error, whatever its name. Nothing in this scope makes the engine raise that kind itself.
///
/// Going the other way, the engine has three kinds FS-01 does not name (`NImpl`, `Circ`,
/// `Cancelled`). Those encode as [`ERR_OTHER`], which is deliberately **not** an ordinal of
/// anything: at 255 it can never be mistaken for a `CellError` member, and the error's own text
/// travels beside it on the wire so the managed side can decide what to do with it.
pub const ERR_NULL: f64 = 0.0;
pub const ERR_DIV0: f64 = 1.0;
pub const ERR_VALUE: f64 = 2.0;
pub const ERR_REF: f64 = 3.0;
pub const ERR_NAME: f64 = 4.0;
pub const ERR_NUM: f64 = 5.0;
pub const ERR_NA: f64 = 6.0;
/// `#SPILL!` — FS-01 §4.3 ordinal 8. Ordinal 7 comes back as [`ERR_NAMELESS`].
pub const ERR_SPILL: f64 = 8.0;
/// `#CALC!` — FS-01 §4.3 ordinal 9.
pub const ERR_CALC: f64 = 9.0;
/// An error of the file that the engine has no kind for. FS-01 §4.3's ordinal of `Unknown`.
pub const ERR_NAMELESS: f64 = 14.0;
/// The ordinals that arrive for such an error.
pub const ERR_WITHOUT_A_KIND: [f64; 6] = [7.0, 10.0, 11.0, 12.0, 13.0, ERR_NAMELESS];
/// An engine error kind FS-01 §4.3 does not name. Not an ordinal — see the note above.
pub const ERR_OTHER: f64 = 255.0;

/// The 1900 date system (`workbookPr/@date1904` absent or `0`) on the wire.
pub const DATE_SYSTEM_1900: u8 = 0;
/// The 1904 date system (`workbookPr/@date1904="1"`) on the wire.
pub const DATE_SYSTEM_1904: u8 = 1;

/// `NameScope::Workbook` on the wire. Any other value is a zero-based sheet index.
pub const SCOPE_WORKBOOK: u32 = u32::MAX;

// -- the analysis form's dependency flags --------------------------------------------------
//
// Each flag is defined by exactly what the shim OBSERVES in the parsed AST, and the managed side
// decides what FS-11 §3.3 step 2 makes of it. Naming them after what is measured rather than after
// the warning they feed is deliberate: a flag called "is an array formula" would be a claim about
// Excel semantics this crate is in no position to make (CONTRIBUTING.md, "never guess Excel behaviour"),
// while "the expression contains an array literal" is a fact about the node the parser produced.

/// A `ReferenceType::External` node — `[1]Sheet1!A1`. FS-11 §3.3 step 2 refuses these (W6101).
pub const FLAG_EXTERNAL_REFERENCE: u32 = 1 << 0;
/// An `ASTNodeType::Array` node — an inline array constant such as `{1,2;3,4}`. It is NOT a claim
/// that the CELL is a CSE or dynamic-array formula, which is a property of how the cell was
/// committed rather than of the text; it is the array shape this scope can observe in a `cfRule`
/// expression, and FS-11 §2.7 (c) row 4 refuses it (see [`crate::preflight::Inspection::refusal`]).
pub const FLAG_ARRAY_LITERAL: u32 = 1 << 1;
/// A `ReferenceType::Table` node — a structured reference such as `Table1[Amount]`. FS-11 §3.2
/// step 2 collects this as a flag and §2.7 (c) row 5 refuses it.
pub const FLAG_STRUCTURED_REFERENCE: u32 = 1 << 2;
/// A defined name the workbook does not declare, or whose text cannot take its place in the
/// expression. FS-11 §3.2 step 3 refuses these (W6104).
pub const FLAG_UNRESOLVED_NAME: u32 = 1 << 3;
/// Something this shim does not hand to the engine because no measurement covers it: a reference
/// over several sheets or one an operator builds, or several cells that cannot be taken one by one
/// ([`crate::shape`]). The analysis lists them in words.
pub const FLAG_UNSUPPORTED: u32 = 1 << 4;

// -- the analysis form's structural-limit flags ---------------------------------------------
//
// FS-11 §3.2's three maxima. All three are the shim's to enforce (ADR-019 decision 4): the engine's
// parser enforces only nesting, and at 72 rather than 64.

/// Formula text longer than [`crate::MAX_FORMULA_CHARS`] characters.
pub const LIMIT_LENGTH: u32 = 1 << 0;
/// Function nesting deeper than [`crate::MAX_NESTING_DEPTH`].
pub const LIMIT_DEPTH: u32 = 1 << 1;
/// A call with more than [`crate::MAX_ARGS`] arguments.
pub const LIMIT_ARGS: u32 = 1 << 2;
/// More levels than are read, of operators for the most part. No maximum of the file format.
pub const LIMIT_LEVELS: u32 = 1 << 3;

// -- the formulas of a workbook --------------------------------------------------------------

/// A formula in one cell.
pub const FORMULA_ORDINARY: u8 = 0;
/// An array formula, with how many rows and columns it fills.
pub const FORMULA_ARRAY: u8 = 1;
/// One that may fill another number of cells when it is calculated again.
pub const FORMULA_DYNAMIC: u8 = 2;
/// The formula of an earlier one of the list, moved here.
pub const FORMULA_SHARED: u8 = 3;

// Why a formula cannot be calculated, one FS-11 §3.3 row each.
pub const REFUSED_PARSER: u32 = 0;
pub const REFUSED_NAME: u32 = 1;
pub const REFUSED_EXTERNAL: u32 = 2;
pub const REFUSED_ARRAY: u32 = 3;
pub const REFUSED_LIMIT: u32 = 4;
pub const REFUSED_CIRCULAR: u32 = 5;
pub const REFUSED_FORM: u32 = 6;

pub type WireResult<T> = Result<T, &'static str>;

/// A bounds-checked little-endian reader over a caller-owned blob.
pub struct Reader<'a> {
    buf: &'a [u8],
    pos: usize,
}

impl<'a> Reader<'a> {
    pub fn new(buf: &'a [u8]) -> Self {
        Self { buf, pos: 0 }
    }

    fn take(&mut self, n: usize) -> WireResult<&'a [u8]> {
        let end = self.pos.checked_add(n).ok_or("length overflow")?;
        let s = self.buf.get(self.pos..end).ok_or("truncated buffer")?;
        self.pos = end;
        Ok(s)
    }

    pub fn u8(&mut self) -> WireResult<u8> {
        Ok(self.take(1)?[0])
    }

    pub fn u32(&mut self) -> WireResult<u32> {
        Ok(u32::from_le_bytes(self.take(4)?.try_into().map_err(|_| "u32")?))
    }

    /// A signed 32-bit word. The analysis form's relative extent is the only field that needs one:
    /// FS-11 §4's `RelativeExtent` carries offsets, and an offset above the origin is negative.
    pub fn i32(&mut self) -> WireResult<i32> {
        Ok(self.u32()? as i32)
    }

    pub fn u64(&mut self) -> WireResult<u64> {
        Ok(u64::from_le_bytes(self.take(8)?.try_into().map_err(|_| "u64")?))
    }

    pub fn i64(&mut self) -> WireResult<i64> {
        Ok(self.u64()? as i64)
    }

    pub fn f64(&mut self) -> WireResult<f64> {
        Ok(f64::from_le_bytes(self.take(8)?.try_into().map_err(|_| "f64")?))
    }

    pub fn bytes(&mut self, n: usize) -> WireResult<&'a [u8]> {
        self.take(n)
    }

    /// A length-prefixed UTF-8 string. Invalid UTF-8 is a fault, not a lossy substitution: a
    /// silently mangled sheet name would resolve a reference to the wrong sheet.
    pub fn string(&mut self) -> WireResult<String> {
        let n = self.u32()? as usize;
        let b = self.take(n)?;
        core::str::from_utf8(b).map(str::to_owned).map_err(|_| "invalid utf-8")
    }

    pub fn expect_magic(&mut self, want: u32) -> WireResult<()> {
        if self.u32()? == want {
            Ok(())
        } else {
            Err("wrong magic")
        }
    }

    /// How many bytes are read, and those that are not.
    pub fn position(&self) -> usize {
        self.pos
    }

    pub fn rest(&self) -> &'a [u8] {
        &self.buf[self.pos..]
    }

    pub fn at_end(&self) -> bool {
        self.pos == self.buf.len()
    }
}

/// A little-endian writer, the mirror of [`Reader`]. Used for every response that is not a value
/// plane — the one plane shape [`ValueWriter`] owns.
#[derive(Default)]
pub struct Writer {
    buf: Vec<u8>,
}

impl Writer {
    pub fn new(magic: u32) -> Self {
        let mut w = Self { buf: Vec::new() };
        w.u32(magic);
        w
    }

    pub fn u32(&mut self, v: u32) {
        self.buf.extend_from_slice(&v.to_le_bytes());
    }

    /// The mirror of [`Reader::i32`], and the same two's-complement bytes: a reader that took the
    /// field as a `u32` would read −1 as 4,294,967,295 rather than fail, so the two sides are
    /// written as a pair.
    pub fn i32(&mut self, v: i32) {
        self.buf.extend_from_slice(&v.to_le_bytes());
    }

    pub fn string(&mut self, v: &str) {
        self.u32(v.len() as u32);
        self.buf.extend_from_slice(v.as_bytes());
    }

    pub fn raw(&mut self, v: &[u8]) {
        self.buf.extend_from_slice(v);
    }

    pub fn finish(self) -> Vec<u8> {
        self.buf
    }
}

/// Byte offset of the kind plane inside a finished value payload: magic, count, pool length.
pub const VALUE_HEADER_BYTES: usize = 12;

/// The value-plane writer. Callers push in cell order; `finish` emits header + four planes.
#[derive(Default)]
pub struct ValueWriter {
    kinds: Vec<u8>,
    nums: Vec<u8>,
    offs: Vec<u8>,
    pool: Vec<u8>,
    off: u32,
    n: u32,
}

impl ValueWriter {
    pub fn new() -> Self {
        let mut w = Self::default();
        w.offs.extend_from_slice(&0u32.to_le_bytes());
        w
    }

    fn push(&mut self, kind: u8, num: f64, text: &str) {
        self.kinds.push(kind);
        self.nums.extend_from_slice(&num.to_le_bytes());
        self.pool.extend_from_slice(text.as_bytes());
        self.off += text.len() as u32;
        self.offs.extend_from_slice(&self.off.to_le_bytes());
        self.n += 1;
    }

    pub fn number(&mut self, v: f64) {
        self.push(KIND_NUMBER, v, "");
    }

    pub fn text(&mut self, v: &str) {
        self.push(KIND_TEXT, 0.0, v);
    }

    pub fn boolean(&mut self, v: bool) {
        self.push(if v { KIND_BOOL_TRUE } else { KIND_BOOL_FALSE }, 0.0, "");
    }

    pub fn empty(&mut self) {
        self.push(KIND_EMPTY, 0.0, "");
    }

    /// `code` is one of the `ERR_*` constants; `text` carries the literal (`#DIV/0!`) so the
    /// caller can render FS-01 §4.3's `Unknown` kind from its source text without a second call.
    pub fn error(&mut self, code: f64, text: &str) {
        self.push(KIND_ERROR, code, text);
    }

    pub fn finish(self) -> Vec<u8> {
        let mut out =
            Vec::with_capacity(VALUE_HEADER_BYTES + self.kinds.len() * 13 + self.pool.len());
        out.extend_from_slice(&MAGIC_VALUES.to_le_bytes());
        out.extend_from_slice(&self.n.to_le_bytes());
        out.extend_from_slice(&(self.pool.len() as u32).to_le_bytes());
        out.extend_from_slice(&self.kinds);
        out.extend_from_slice(&self.nums);
        out.extend_from_slice(&self.offs);
        out.extend_from_slice(&self.pool);
        out
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The round trip the format exists for: everything written is read back identically, and the
    /// reader ends exactly at the end of the buffer rather than somewhere inside it.
    #[test]
    fn every_value_kind_round_trips_through_the_three_planes() {
        let mut w = ValueWriter::new();
        w.number(1.5);
        w.text("h\u{e9}llo");
        w.boolean(true);
        w.boolean(false);
        w.empty();
        w.error(ERR_DIV0, "#DIV/0!");
        let bytes = w.finish();

        let mut r = Reader::new(&bytes);
        r.expect_magic(MAGIC_VALUES).expect("magic");
        let n = r.u32().expect("count") as usize;
        assert_eq!(n, 6);
        let pool_len = r.u32().expect("pool length") as usize;
        let kinds = r.bytes(n).expect("kinds").to_vec();
        assert_eq!(
            kinds,
            vec![KIND_NUMBER, KIND_TEXT, KIND_BOOL_TRUE, KIND_BOOL_FALSE, KIND_EMPTY, KIND_ERROR]
        );
        let nums: Vec<f64> = (0..n).map(|_| r.f64().expect("number")).collect();
        assert_eq!(nums[0], 1.5);
        assert_eq!(nums[5], ERR_DIV0);
        let offs: Vec<usize> = (0..=n).map(|_| r.u32().expect("offset") as usize).collect();
        let pool = r.bytes(pool_len).expect("pool");
        assert_eq!(core::str::from_utf8(&pool[offs[1]..offs[2]]).unwrap(), "h\u{e9}llo");
        assert_eq!(core::str::from_utf8(&pool[offs[5]..offs[6]]).unwrap(), "#DIV/0!");
        assert!(r.at_end(), "the payload is exactly as long as its planes");
    }

    /// A truncated blob is an `Err`, never a panic and never a read past the end — the property
    /// that lets a malformed request from the managed side be FS-11 §3.7's fault rather than a
    /// crash inside the P/Invoke.
    #[test]
    fn a_truncated_buffer_is_an_error_at_every_length() {
        let mut w = ValueWriter::new();
        w.text("abc");
        let full = w.finish();
        for cut in 0..full.len() {
            let mut r = Reader::new(&full[..cut]);
            let read = (|| -> WireResult<()> {
                r.expect_magic(MAGIC_VALUES)?;
                let n = r.u32()? as usize;
                let pool_len = r.u32()? as usize;
                r.bytes(n)?;
                for _ in 0..n {
                    r.f64()?;
                }
                for _ in 0..=n {
                    r.u32()?;
                }
                r.bytes(pool_len)?;
                Ok(())
            })();
            assert!(read.is_err(), "a {cut}-byte prefix must not read as a whole payload");
        }
    }

    #[test]
    fn the_wrong_magic_is_refused_rather_than_read_as_the_right_one() {
        let mut w = Writer::new(MAGIC_PREPARED);
        w.u32(7);
        let bytes = w.finish();
        let mut r = Reader::new(&bytes);
        assert_eq!(r.expect_magic(MAGIC_FORMATTING), Err("wrong magic"));
    }

    /// The request magic and the two response magics are three different words. They are one
    /// entry point's vocabulary now that FS-11 §5.2 gives the scope one export, and a copy-paste
    /// that made two of them equal would let a response be read as a request.
    #[test]
    fn the_formatting_call_s_three_magics_are_distinct() {
        let magics = [MAGIC_FORMATTING, MAGIC_PREPARED, MAGIC_VALUES, MAGIC_ENGINE_INFO];
        for (i, a) in magics.iter().enumerate() {
            for b in &magics[i + 1..] {
                assert_ne!(a, b, "two of the formatting call's magics are the same word");
            }
        }
    }

    /// A negative offset survives the round trip as itself. `RelativeExtent`'s two minima are
    /// negative for every expression whose relative references sit above or left of the origin,
    /// which is most of them.
    #[test]
    fn a_negative_offset_round_trips_as_a_signed_word() {
        let mut w = Writer::new(MAGIC_PREPARED);
        w.i32(-9);
        w.i32(0);
        w.i32(i32::MIN);
        let bytes = w.finish();
        let mut r = Reader::new(&bytes);
        r.expect_magic(MAGIC_PREPARED).expect("magic");
        assert_eq!(r.i32().expect("first"), -9);
        assert_eq!(r.i32().expect("second"), 0);
        assert_eq!(r.i32().expect("third"), i32::MIN);
        assert!(r.at_end());
    }

    /// The string writer and the string reader are one format, and a non-ASCII string is length-
    /// prefixed in BYTES rather than in characters.
    #[test]
    fn strings_round_trip_by_byte_length() {
        let mut w = Writer::new(MAGIC_PREPARED);
        w.string("Sheet1");
        w.string("Feuille_\u{e9}");
        w.string("");
        let bytes = w.finish();
        let mut r = Reader::new(&bytes);
        r.expect_magic(MAGIC_PREPARED).expect("magic");
        assert_eq!(r.string().expect("first"), "Sheet1");
        assert_eq!(r.string().expect("second"), "Feuille_\u{e9}");
        assert_eq!(r.string().expect("third"), "");
        assert!(r.at_end());
    }
}
