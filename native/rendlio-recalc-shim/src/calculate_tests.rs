//! The formulas of a workbook through the exported symbols. What they come to is compared with Excel in
//! the native test lane, over `spec/fixtures/REC/calculated-cells`; here is what that cannot show: the
//! order, the questions, and what is refused.

use super::*;

/// A row, a column and a number.
type Number = (u32, u32, f64);

/// The sheet, the cell, the cells of an array formula, and the formula, or the number of the one it shares
/// its text with.
type Formula = (u32, u32, u32, Option<(u32, u32)>, Result<&'static str, u32>);

const OF_ONE_SHEET: &[Number] =
    &[(1, 1, 2.0), (2, 1, 3.0), (3, 1, 5.0), (1, 2, 1.0), (2, 2, 0.0), (3, 2, 4.0)];

#[derive(Default)]
struct Book {
    sheets: Vec<(&'static str, &'static [Number])>,
    names: Vec<(&'static str, u32, &'static str)>,
    formulas: Vec<Formula>,
}

/// One sheet with formulas from C1 down.
fn below_c1(formulas: &[&'static str]) -> Book {
    let mut book = Book { sheets: vec![("S", OF_ONE_SHEET)], ..Default::default() };
    for (row, text) in (1..).zip(formulas) {
        book.formulas.push((0, row, 3, None, Ok(text)));
    }
    book
}

impl Book {
    fn request(&self) -> Vec<u8> {
        let mut w = wire::Writer::new(wire::MAGIC_FORMULAS);
        w.raw(&[wire::DATE_SYSTEM_1900]);
        w.u32(self.sheets.len() as u32);
        for (name, cells) in &self.sheets {
            w.string(name);
            w.u32(cells.len() as u32);
            w.raw(&vec![wire::KIND_NUMBER; cells.len()]);
            cells.iter().for_each(|(_, _, n)| w.raw(&n.to_le_bytes()));
            (0..=cells.len() + 1).for_each(|_| w.u32(0)); // no texts
            for (row, col, _) in *cells {
                w.u32(*row);
                w.u32(*col);
            }
        }
        w.u32(self.names.len() as u32);
        for (name, scope, text) in &self.names {
            w.string(name);
            w.u32(*scope);
            w.string(text);
        }
        w.u32(0); // no tables
        for _ in &self.sheets {
            w.raw(&[0]); // no filter, and no hidden row
            w.u32(0);
        }
        w.u32(self.formulas.len() as u32);
        for (sheet, row, col, size, text) in &self.formulas {
            [sheet, row, col].into_iter().for_each(|n| w.u32(*n));
            match (size, text) {
                (_, Err(first)) => {
                    w.raw(&[wire::FORMULA_SHARED]);
                    w.u32(*first);
                }
                (Some((rows, columns)), Ok(text)) => {
                    w.raw(&[wire::FORMULA_ARRAY]);
                    w.u32(*rows);
                    w.u32(*columns);
                    w.string(text);
                }
                (None, Ok(text)) => {
                    w.raw(&[wire::FORMULA_ORDINARY]);
                    w.string(text);
                }
            }
        }
        w.finish()
    }

    fn open(&self) -> Open {
        let mut o = Vec::new();
        o.extend_from_slice(&wire::MAGIC_OPTIONS.to_le_bytes());
        o.extend_from_slice(&1_789_084_800_i64.to_le_bytes());
        o.extend_from_slice(&3u32.to_le_bytes());
        o.extend_from_slice(b"UTC");
        o.extend_from_slice(&0u64.to_le_bytes());
        let (mut engine, mut formulas) = (core::ptr::null_mut(), core::ptr::null_mut());
        let (blob, mut out) = (self.request(), RBuf::empty());
        unsafe {
            assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);
            let status = rendlio_recalc_v1_load_formulas(
                engine,
                blob.as_ptr(),
                blob.len(),
                &mut formulas,
                &mut out,
            );
            assert_eq!(status, OK, "{}", last_error(engine));
        }
        let facts = taken(&mut out);
        let mut r = wire::Reader::new(&facts);
        r.expect_magic(wire::MAGIC_FACTS).expect("facts");
        r.u32().expect("cells");
        let place = |r: &mut wire::Reader<'_>| {
            let [_, sheet, row, col] = [0; 4].map(|_| r.u32().expect("a place"));
            cell_name(self.sheets[sheet as usize].0, row, col)
        };
        for _ in 0..r.u32().expect("calls") {
            r.string().expect("a call");
            place(&mut r);
        }
        let mut refused = Vec::new();
        for _ in 0..r.u32().expect("refusals") {
            let (kind, subject, detail) =
                (r.u32().unwrap(), r.string().unwrap(), r.string().unwrap());
            refused.push((kind, format!("{subject}{detail} at {}", place(&mut r))));
        }
        Open { engine, formulas, refused, texts: Vec::new(), asked: Vec::new() }
    }

    /// Every result as `C1=3`, in the order they are made, or why there are none.
    fn results(&self) -> Result<Vec<String>, String> {
        let mut open = self.open();
        assert!(open.refused.is_empty(), "{:?}", open.refused);
        let mut all = Vec::new();
        loop {
            let some = open.next(100)?;
            if some.is_empty() {
                return Ok(all);
            }
            all.extend(some);
        }
    }
}

struct Open {
    engine: *mut c_void,
    formulas: *mut c_void,
    refused: Vec<(u32, String)>,
    /// The answers for the next call, and what the last one asked.
    texts: Vec<u8>,
    asked: Vec<String>,
}

impl Drop for Open {
    fn drop(&mut self) {
        unsafe {
            rendlio_recalc_v1_destroy_formulas(self.formulas);
            rendlio_recalc_v1_destroy(self.engine);
        }
    }
}

impl Open {
    fn next(&mut self, count: u32) -> Result<Vec<String>, String> {
        let mut out = RBuf::empty();
        let (blob, len) = (self.texts.as_ptr(), self.texts.len());
        let status =
            unsafe { rendlio_recalc_v1_calculate(self.formulas, count, blob, len, &mut out) };
        if status != OK {
            assert_eq!(status, ERR_REFUSED);
            return Err(last_error(self.engine));
        }
        let bytes = taken(&mut out);
        let mut r = wire::Reader::new(&bytes);
        r.expect_magic(wire::MAGIC_RESULTS).expect("results");
        self.asked.clear();
        for _ in 0..r.u32().expect("questions") {
            let value = match r.u8().expect("a kind") {
                wire::TEXT_OF_NUMBER => r.f64().expect("a number").to_string(),
                _ => r.string().expect("a text"),
            };
            self.asked.push(format!("{value} as {}", r.string().expect("a format")));
        }
        let mut places = Vec::new();
        for _ in 0..r.u32().expect("places") {
            let [_, row, col] = [0; 3].map(|_| r.u32().expect("a place"));
            places.push((row, col));
        }
        let values = values(&mut r);
        assert_eq!(values.len(), places.len());
        let said = |((row, col), value)| format!("{}={value}", &cell_name("", row, col)[1..]);
        Ok(places.into_iter().zip(values).map(said).collect())
    }

    fn answer(&mut self, texts: &[&str]) {
        let mut w = wire::Writer::new(wire::MAGIC_TEXTS);
        w.u32(texts.len() as u32);
        for text in texts {
            w.raw(&[wire::TEXT_WRITTEN]);
            w.string(text);
        }
        self.texts = w.finish();
    }
}

/// The values of an answer. An error has its text beside it.
fn values(r: &mut wire::Reader<'_>) -> Vec<String> {
    r.expect_magic(wire::MAGIC_VALUES).expect("values");
    let [n, length] = [0; 2].map(|_| r.u32().expect("a count") as usize);
    let kinds = r.bytes(n).expect("kinds").to_vec();
    let numbers: Vec<f64> = (0..n).map(|_| r.f64().expect("a number")).collect();
    let ends: Vec<usize> = (0..=n).map(|_| r.u32().expect("a place") as usize).collect();
    let texts = std::str::from_utf8(r.bytes(length).expect("texts")).expect("a text");
    (0..n)
        .map(|i| match kinds[i] {
            wire::KIND_TEXT | wire::KIND_ERROR => texts[ends[i]..ends[i + 1]].to_string(),
            _ => numbers[i].to_string(),
        })
        .collect()
}

fn taken(buf: &mut RBuf) -> Vec<u8> {
    let bytes = unsafe { core::slice::from_raw_parts(buf.ptr, buf.len) }.to_vec();
    unsafe { rendlio_recalc_v1_free(buf) };
    bytes
}

fn last_error(engine: *mut c_void) -> String {
    let mut out = RBuf::empty();
    unsafe { rendlio_recalc_v1_last_error(engine, &mut out) };
    String::from_utf8(taken(&mut out)).expect("a message")
}

#[test]
fn a_formula_comes_after_those_it_reads() {
    let book = below_c1(&["C3*2", "SUM(A1:A3)", "C2+1"]);
    assert_eq!(book.results().unwrap(), ["C2=10", "C3=11", "C1=22"]);
}

#[test]
fn a_shared_formula_and_an_array_formula_fill_their_cells() {
    let mut book = below_c1(&["A1*$B1"]);
    book.formulas.push((0, 2, 3, None, Err(0)));
    book.formulas.push((0, 1, 5, Some((2, 1)), Ok("A1:A2*10")));
    assert_eq!(book.results().unwrap(), ["C1=2", "C2=0", "E1=20", "E2=30"]);
}

#[test]
fn a_circle_is_refused_where_it_closes() {
    let refused = &below_c1(&["C2", "C3", "C1+1"]).open().refused;
    assert_eq!(refused.len(), 1);
    assert_eq!(refused[0].0, wire::REFUSED_CIRCULAR);
}

/// `C2` picks `C1` out of a range it stands in itself, and Excel does so too.
#[test]
fn a_cell_picked_out_of_a_range_is_calculated_when_it_is_needed() {
    let book = below_c1(&["INDEX($C$1:$C$3,3)+1", "INDEX($C$1:$C$3,ROW()-1)*10", "A1"]);
    assert_eq!(book.results().unwrap(), ["C3=2", "C1=3", "C2=30"]);
    let why = below_c1(&["INDEX($C$1:$C$3,2)", "INDEX($C$1:$C$3,1)"]).results().unwrap_err();
    assert!(why.contains("a formula that reads itself (S!"), "{why}");
}

/// Of a column in a branch an ordinary formula reads the cell beside it, and no other.
#[test]
fn a_branch_reads_one_cell_of_a_column() {
    let book = below_c1(&["A1", "IF(A2>0,C1,0)", "IF(A3>9,1,$C$1:$C$2)"]);
    assert_eq!(book.results().unwrap(), ["C1=2", "C2=2", "C3=#VALUE!"]);
}

#[test]
fn a_reference_over_several_sheets_is_one_to_each() {
    let mut book = below_c1(&["SUM(S:U!A1)", "MAX(U:S!A1:A2)"]);
    book.sheets.push(("T", &[(1, 1, 10.0), (2, 1, 70.0)]));
    book.sheets.push(("U", &[(1, 1, 100.0)]));
    assert_eq!(book.results().unwrap(), ["C1=112", "C2=100"]);
}

#[test]
fn a_function_or_a_name_excel_does_not_know_is_its_error() {
    let mut book = below_c1(&[
        "CONCAT(1,2)",
        "nowhere+1",
        "_xlfn.CONCAT(1,2)",
        "IFERROR(nowhere,7)",
        "T!rate",
    ]);
    book.sheets.push(("T", &[]));
    book.names = vec![("rate", 1, "0.19"), ("rate", wire::SCOPE_WORKBOOK, "0.07")];
    let expected = ["C1=#NAME?", "C2=#NAME?", "C3=12", "C4=7", "C5=0.19"];
    assert_eq!(book.results().unwrap(), expected);
}

/// The caller writes numbers in formats. A formula waits for the answers, and those before it do not.
#[test]
fn a_text_is_asked_of_the_caller() {
    let mut open = below_c1(&[
        "A1*2",
        "TEXT(A1,\"0.0\")&TEXT(A2,\"d\")",
        "TEXT(TEXT(A1,\"0.0\"),\"@\")",
        "TEXT(\"x\",\"@@\")",
    ])
    .open();
    assert_eq!(open.next(100).unwrap(), ["C1=4"]);
    assert_eq!(open.asked, ["2 as 0.0", "3 as d"]);
    open.answer(&["2.0", "3"]);
    // The answer for 2 is known by now; what is asked of it is new.
    assert_eq!(open.next(100).unwrap(), ["C2=2.03"]);
    assert_eq!(open.asked, ["2 as @"]);
    open.answer(&["two"]);
    assert_eq!(open.next(100).unwrap(), ["C3=two"]);
    assert_eq!(open.asked, ["x as @@"]);
    open.answer(&["xx"]);
    assert_eq!(open.next(100).unwrap(), ["C4=xx"]);
    open.texts.clear();
    assert!(open.next(100).unwrap().is_empty() && open.asked.is_empty());
}

#[test]
fn what_cannot_be_calculated_is_said_all_at_once() {
    let mut book = below_c1(&["[1]Sheet1!A1", "own", "A1:INDEX(A:A,3)", "SUM(", "N(A1:A2)", "A1"]);
    book.sheets.push(("T", &[]));
    book.names = vec![("own", 1, "T!$A$1")];
    let refused = &book.open().refused;
    let kinds: Vec<u32> = refused.iter().map(|(kind, _)| *kind).collect();
    let expected = [
        wire::REFUSED_EXTERNAL,
        wire::REFUSED_NAME,
        wire::REFUSED_FORM,
        wire::REFUSED_PARSER,
        wire::REFUSED_FORM,
    ];
    assert_eq!(kinds, expected, "{refused:?}");
}

/// A few bytes of a file would take all the memory there is.
#[test]
fn an_array_formula_does_not_fill_its_cells_with_any_length_of_text() {
    let mut book = below_c1(&[]);
    book.formulas.push((0, 1, 5, Some((8_300, 1)), Ok("REPT(\"x\",32767)")));
    let refused = book.results().unwrap_err();
    assert!(refused.contains("more text than"), "{refused}");
}

/// A deep chain takes no stack.
#[test]
fn a_chain_of_a_hundred_thousand_cells_is_followed() {
    let mut book = below_c1(&["C2+1"]);
    let last = 100_000;
    (2..last).for_each(|row| book.formulas.push((0, row, 3, None, Err(0))));
    book.formulas.push((0, last, 3, None, Ok("1")));
    let mut open = book.open();
    let some = open.next(last).unwrap();
    assert_eq!(some.last().map(String::as_str), Some("C1=100000"));
}

#[test]
fn a_formula_of_a_kind_or_in_a_cell_that_is_not_there_is_a_fault() {
    let mut e = core::ptr::null_mut();
    let mut out = RBuf::empty();
    let mut formulas = core::ptr::null_mut();
    let good = below_c1(&["A1"]).request();
    let mut o = wire::MAGIC_OPTIONS.to_le_bytes().to_vec();
    o.extend_from_slice(&1_789_084_800_i64.to_le_bytes());
    o.extend_from_slice(&3u32.to_le_bytes());
    o.extend_from_slice(b"UTC");
    o.extend_from_slice(&0u64.to_le_bytes());
    assert_eq!(unsafe { rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut e) }, OK);
    // From the end: the text, its length, the kind, the column, the row and the sheet.
    let end = good.len();
    for (from, value) in [(end - 7, 9), (end - 11, 0), (end - 15, 0), (end - 19, 5)] {
        let mut bad = good.clone();
        bad[from] = value;
        let status = unsafe {
            rendlio_recalc_v1_load_formulas(e, bad.as_ptr(), bad.len(), &mut formulas, &mut out)
        };
        assert_eq!(status, ERR_WIRE, "{from}");
    }
    unsafe { rendlio_recalc_v1_destroy(e) };
}
