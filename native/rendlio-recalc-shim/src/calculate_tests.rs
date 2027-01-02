//! The formulas of a workbook through the exported symbols. What they come to is compared with Excel in
//! the native test lane, over `spec/fixtures/REC/calculated-cells`; here is what that cannot show: the
//! order, the questions, and what is refused.

use super::*;
use crate::tables::Table;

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
    tables: Vec<Table>,
    formulas: Vec<Formula>,
    is_1904: bool,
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
        w.raw(&[if self.is_1904 { wire::DATE_SYSTEM_1904 } else { wire::DATE_SYSTEM_1900 }]);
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
        w.u32(self.tables.len() as u32);
        for table in &self.tables {
            w.string(&table.name);
            w.u32(table.sheet as u32);
            [table.top, table.left, table.bottom, table.right].into_iter().for_each(|n| w.u32(n));
            w.raw(&[u8::from(table.has_header), u8::from(table.has_totals)]);
            w.u32(table.columns.len() as u32);
            table.columns.iter().for_each(|column| w.string(column));
        }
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
        let blob = self.request();
        unsafe {
            assert_eq!(rendlio_recalc_v1_create(o.as_ptr(), o.len(), &mut engine), OK);
            let status =
                rendlio_recalc_v1_load_formulas(engine, blob.as_ptr(), blob.len(), &mut formulas);
            assert_eq!(status, OK, "{}", last_error(engine));
        }
        let mut slices = 0;
        let facts = loop {
            let mut out = RBuf::empty();
            let status = unsafe { rendlio_recalc_v1_read_formulas(formulas, &mut out) };
            assert_eq!(status, OK, "{}", last_error(engine));
            slices += 1;
            if !out.ptr.is_null() {
                break taken(&mut out);
            }
        };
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
        Open { engine, formulas, refused, slices, texts: Vec::new(), asked: Vec::new() }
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
    /// How many calls it took to read the formulas.
    slices: usize,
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

/// What picks one of its arguments hands a column on whole where the function around it takes one, as `IF`
/// does. `IFERROR` and `IFNA` do so in an array formula alone.
#[test]
fn a_choice_hands_a_column_on() {
    let ordinary = [
        ("SUM(_xlfn.SWITCH(2,1,9,2,$A$1:$A$3))", "C1=10"),
        ("_xlfn.SWITCH(2,1,9,2,$A$1:$A$3)", "C2=3"),
        ("MAX(_xlfn.IFS(FALSE,9,TRUE,$A$1:$A$3))", "C3=5"),
        ("COUNT(_xlfn.SWITCH(7,1,9,$A$1:$A$3))", "C4=3"),
        ("SUM(IFERROR(1/0,$A$1:$A$3))", "C5=#VALUE!"),
        ("SUMPRODUCT(_xlfn.IFS(TRUE,$A$1:$A$3)*1)", "C6=10"),
        ("SUM(_xlfn.IFS(TRUE,$A$1:$A$3)*2)", "C7=20"),
        ("_xlfn.IFS(TRUE,$A$1:$A$3)*2", "C8=#VALUE!"),
    ];
    let mut book = below_c1(&ordinary.map(|(text, _)| text));
    let arrays = [
        ("SUM(_xlfn.IFNA(1,$A$1:$A$3))", "E1=1"),
        ("SUM(IFERROR(1/0,$A$1:$A$3))", "E2=10"),
        ("SUM(IFERROR(1/($A$1:$A$3-2),$A$1:$A$3))", "E3=3.3333333333333335"),
    ];
    for (row, (text, _)) in (1..).zip(arrays) {
        book.formulas.push((0, row, 5, Some((1, 1)), Ok(text)));
    }
    let expected: Vec<_> = ordinary.iter().chain(&arrays).map(|(_, value)| *value).collect();
    assert_eq!(book.results().unwrap(), expected);
}

/// `IFERROR` hands an empty cell on as nothing, and that is no number to `SUMPRODUCT`.
#[test]
fn an_empty_cell_handed_on_is_no_number() {
    let book = below_c1(&["SUM(IFERROR(B9,7))", "SUMPRODUCT(IFERROR(B9,7))", "SUMPRODUCT(B1)"]);
    assert_eq!(book.results().unwrap(), ["C1=0", "C2=#VALUE!", "C3=1"]);
    assert!(below_c1(&["NPV(0.1,IFERROR(B9,7),100)"]).results().is_err());
    let mut book = below_c1(&[]);
    book.formulas.push((0, 1, 5, Some((1, 1)), Ok("ROWS(IFERROR(B9,$A$1:$A$3))")));
    assert!(book.results().is_err());
}

/// Excel 16.0.20625 on 2027-01-02, and the computed errors on 2026-12-30. H1 is `#DIV/0!`.
#[test]
fn an_error_in_the_place_of_cells_is_the_answer() {
    for (formula, expected) in [
        ("INDEX(1/0,2)", "#DIV/0!"),
        ("LOOKUP(1,1/0)", "#DIV/0!"),
        ("VLOOKUP(1,1/0,1)", "#DIV/0!"),
        ("HLOOKUP(1,1/0,1)", "#DIV/0!"),
        ("SUBTOTAL(109,#REF!)", "#REF!"),
        ("SUBTOTAL(9,A1:A3,#REF!)", "#REF!"),
        ("SUBTOTAL(0,#REF!)", "#REF!"),
        ("SUBTOTAL(9,nowhere)", "#NAME?"),
        ("_xlfn.AGGREGATE(9,6,#REF!)", "#REF!"),
        ("_xlfn.AGGREGATE(14,6,A1:A3,#REF!)", "#REF!"),
        ("SUMIF(#REF!,1)", "#REF!"),
        ("SUMIF(A1:A3,1,#REF!)", "#REF!"),
        ("SUMIFS(A1:A3,B1:B3,1,#REF!,2)", "#REF!"),
        ("COUNTIFS(A1:A3,1,#REF!,2)", "#REF!"),
        ("AVERAGEIF(#REF!,1)", "#REF!"),
        ("_xlfn.MAXIFS(#REF!,A1:A3,1)", "#REF!"),
        ("COUNTBLANK(#REF!)", "#REF!"),
        ("RANK(4,#REF!)", "#REF!"),
        ("VLOOKUP(\"Lamp\",#REF!,2,FALSE)", "#REF!"),
        ("HLOOKUP(\"Lamp\",#REF!,2,FALSE)", "#REF!"),
        ("LOOKUP(99,A1:A3,#REF!)", "#REF!"),
        ("LOOKUP(0,A1:A3,#REF!)", "#REF!"),
        ("ROW(#REF!)", "#REF!"),
        ("COLUMN(#REF!)", "#REF!"),
        ("ROWS(#REF!)", "#REF!"),
        ("IFERROR(SUBTOTAL(9,#REF!),7)", "7"),
        // What is looked for, the rank and the number of a total come before it with their own error.
        ("SUBTOTAL(H1,#REF!)", "#DIV/0!"),
        ("SUBTOTAL(\"x\",#REF!)", "#VALUE!"),
        ("_xlfn.AGGREGATE(9,H1,#REF!)", "#DIV/0!"),
        ("RANK(H1,#REF!)", "#DIV/0!"),
        ("RANK(\"abc\",#REF!)", "#VALUE!"),
        ("VLOOKUP(1/0,#REF!,2,FALSE)", "#DIV/0!"),
        ("LOOKUP(H1,#REF!)", "#DIV/0!"),
        ("LOOKUP(H1,A1:A3,#REF!)", "#DIV/0!"),
        // A criterion and what follows do not.
        ("SUMIF(A1:A3,1/0,#REF!)", "#REF!"),
        ("SUMIFS(H1,B1:B3,H1,#REF!,2)", "#REF!"),
        ("VLOOKUP(1,#REF!,2,H1)", "#REF!"),
        ("INDEX(#REF!,H1)", "#REF!"),
        // No number is what these count.
        ("COUNT(#REF!)", "0"),
        ("COUNT(#REF!,A1:A3)", "3"),
        ("COUNT(1,#N/A)", "1"),
        ("COUNTA(#REF!,A1:A3)", "4"),
    ] {
        let mut book = below_c1(&[formula]);
        book.formulas.push((0, 1, 8, None, Ok("1/0")));
        let results = book.results().unwrap();
        assert!(results.contains(&format!("C1={expected}")), "{formula}: {results:?}");
    }
    // Each of several values is looked for by itself, and of two different errors nobody has said which.
    let book = below_c1(&["SUMPRODUCT(LOOKUP({1,2},#REF!))", "SUM(SUBTOTAL({9,109},#REF!))"]);
    assert_eq!(book.results().unwrap(), ["C1=#REF!", "C2=#REF!"]);
    assert!(below_c1(&["SUMIF(#REF!,1,nowhere)"]).results().is_err());
}

/// `[Qty]` is a column of the table around the formula, `#REF!` outside of one, and in a name `#REF!` also
/// where the name is read inside (Excel 16.0.20625, 2027-01-02).
#[test]
fn a_reference_that_names_no_table_is_read_where_it_stands() {
    let mut book = below_c1(&[]);
    book.tables.push(Table {
        name: "Sales".to_string(),
        sheet: 0,
        top: 1,
        left: 1,
        bottom: 4,
        right: 4,
        has_header: true,
        has_totals: true,
        columns: ["Qty", "Price, net", "Line", "Share"].map(str::to_string).to_vec(),
    });
    // A table of the column's name is not meant.
    book.tables.push(Table {
        name: "Qty".to_string(),
        top: 9,
        bottom: 12,
        ..book.tables[0].clone()
    });
    book.names = vec![
        ("total", wire::SCOPE_WORKBOOK, "IFERROR(SUM([Qty]),80)"),
        ("ours", wire::SCOPE_WORKBOOK, "Sales[[#This Row],[Qty]]"),
    ];
    for (row, col, text) in [
        (2, 3, Ok("[[#This Row],[Qty]]*2")),
        (2, 4, Ok("total+ours")),
        (4, 1, Ok("SUBTOTAL(109,[Qty])")),
        (4, 2, Ok("SUM([Price, net])")),
        (5, 1, Ok("SUBTOTAL(109,[Qty])")),
        (5, 2, Ok("SUM(Sales[Qty])")),
        // The first of those that share it stands outside, and they all do as it does.
        (3, 5, Ok("COUNT([Qty])")),
        (3, 4, Err(6)),
    ] {
        book.formulas.push((0, row, col, None, text));
    }
    let mut results = book.results().unwrap();
    results.sort();
    let expected = ["A4=8", "A5=#REF!", "B4=4", "B5=8", "C2=6", "D2=83", "D3=0", "E3=0"];
    assert_eq!(results, expected);
}

/// A running total begins in a cell and ends in the table: `SUM(C$2:[@Qty])` is saved so. The cell and the colon
/// are no part of the table's name, and a total that is not calculated is refused by name: `#REF!`, which
/// Excel has for a table that is not there, is not what it has here (16.0.20625, 2027-01-02).
#[test]
fn a_range_from_a_cell_to_a_table_is_no_table_that_is_missing() {
    let mut wrong = Vec::new();
    for (formula, expected) in [
        ("SUM(A$2:Sales[[#This Row],[Qty]])", "8"),
        ("SUM(A$2:[[#This Row],[Qty]])", "8"),
        ("SUM(A$2:[[#This Row],Qty])", "8"),
        ("SUM(S!$A$2:Sales[[#This Row],[Qty]])", "8"),
        ("SUM(first:Sales[[#This Row],[Qty]])", "8"),
        ("COUNTA(A$2:Sales[[#This Row],[Qty]])", "2"),
        ("IFERROR(SUM(A$2:Sales[Qty]),0)", "8"),
    ] {
        let mut book = below_c1(&[]);
        book.names = vec![("first", wire::SCOPE_WORKBOOK, "S!$A$2")];
        book.tables.push(Table {
            name: "Sales".to_string(),
            sheet: 0,
            top: 1,
            left: 1,
            bottom: 3,
            right: 4,
            has_header: true,
            has_totals: false,
            columns: ["Qty", "Price", "Line", "Share"].map(str::to_string).to_vec(),
        });
        book.formulas.push((0, 3, 3, None, Ok(formula)));
        if book.open().refused.is_empty() {
            let results = book.results().unwrap();
            if results != [format!("C3={expected}")] {
                wrong.push(format!("{formula}: Excel {expected}, here {results:?}"));
            }
        }
    }
    assert!(wrong.is_empty(), "{wrong:#?}");
}

/// The half that 2.025 is short of in binary is short in Excel too, and a later month is counted in the year
/// of the first date, but for one early in March: that is counted in its own.
#[test]
fn halves_and_the_days_of_a_year_are_excels() {
    let book = below_c1(&[
        "MROUND(2.025,0.05)",
        "MROUND(17.825,0.05)",
        "MROUND(-4.05,-0.1)",
        "MROUND(7.5,3)",
        "DATEDIF(43888,43906,\"yd\")", // 27 February to 16 March 2020
        "DATEDIF(42263,42570,\"YD\")", // 16 September 2015 to 19 July 2016
        "DATEDIF(43861,44256,\"yd\")", // 31 January 2020 to 1 March 2021
    ]);
    let expected = ["C1=2", "C2=17.8", "C3=-4", "C4=9", "C5=18", "C6=307", "C7=29"];
    assert_eq!(book.results().unwrap(), expected);
}

/// From 31 January to 28 February 2026, in the two calendars a workbook can have.
#[test]
fn a_share_of_a_year_counts_a_day_later_in_the_calendar_of_1904() {
    let mut book = below_c1(&["YEARFRAC(46053,46081)*360", "YEARFRAC(46053,46081,4)*360"]);
    assert_eq!(book.results().unwrap(), ["C1=28", "C2=28"]);
    book = below_c1(&["YEARFRAC(44591,44619)*360", "YEARFRAC(44591,44619,4)*360"]);
    book.is_1904 = true;
    assert_eq!(book.results().unwrap(), ["C1=30", "C2=30"]);
}

#[test]
fn a_reference_over_several_sheets_is_one_to_each() {
    let mut book = below_c1(&["SUM(S:U!A1)", "MAX(U:S!A1:A2)"]);
    book.sheets.push(("T", &[(1, 1, 10.0), (2, 1, 70.0)]));
    book.sheets.push(("U", &[(1, 1, 100.0)]));
    assert_eq!(book.results().unwrap(), ["C1=112", "C2=100"]);
}

/// Excel has 255 arguments in a call, and a reference over a year of sheets is one of them.
#[test]
fn a_reference_goes_over_more_sheets_than_a_call_has_arguments() {
    const ONE: &[Number] = &[(1, 1, 2.0)];
    let sheets = (1..=365).map(|day| (&*String::leak(format!("D{day:03}x")), ONE)).collect();
    let mut book = Book { sheets, ..Default::default() };
    book.formulas.push((0, 1, 3, None, Ok("SUM(D001x:D365x!A1)")));
    assert_eq!(book.results().unwrap(), ["C1=730"]);

    let most: &'static str = String::leak(format!("SUM({}1)", "1,".repeat(255)));
    book.formulas = vec![(0, 1, 3, None, Ok(most))];
    assert_eq!(book.open().refused[0].0, wire::REFUSED_LIMIT);
}

/// Excel puts one pair of quotation marks around both names. Whatever else is written it reads as no such
/// reference, or as none at all.
#[test]
fn several_sheets_are_named_as_excel_names_them() {
    let with_sheets = |text: &'static str| {
        let mut book = below_c1(&[text]);
        book.sheets.push(("Jan 2026", &[(1, 1, 10.0)]));
        book.sheets.push(("Q1", &[(1, 1, 100.0)]));
        book.sheets.push(("Mar", &[(1, 1, 1000.0)]));
        book
    };
    for (text, expected) in [
        ("SUM('Jan 2026:Q1'!A1)", "C1=110"),
        ("SUM('Q1:Mar'!A1:B2)", "C1=1100"),
        ("COUNT('S:Mar'!A1)", "C1=4"),
        ("SUM(S:Mar!A1)", "C1=1112"),
    ] {
        assert_eq!(with_sheets(text).results().unwrap(), [expected], "{text}");
    }
    for text in ["SUM('Jan 2026':'Q1'!A1)", "SUM(Q1:Mar!A1)", "SUM(S:Q1!A1)", "'Jan 2026:Q1'!A1"] {
        assert_eq!(with_sheets(text).open().refused[0].0, wire::REFUSED_FORM, "{text}");
    }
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

/// `part` over and over, as often as a formula has room for it, and a last cell.
fn chain(part: &str, length: usize) -> &'static str {
    String::leak(format!("{}A1", part.repeat((length - 2) / part.len())))
}

/// Does `body` on a stack of half a megabyte, which is less than a server gives.
fn on_a_small_stack<T: Send + 'static>(body: impl FnOnce() -> T + Send + 'static) -> T {
    std::thread::Builder::new().stack_size(1 << 19).spawn(body).unwrap().join().unwrap()
}

/// What a file can hold in one cell, 8,192 characters, and all of it one thing over and over.
#[test]
fn a_formula_of_one_operator_over_and_over_ends_nothing() {
    for (part, expected) in [
        ("A1+", "C1=5462"),
        ("A1=", "C1=0"),
        ("1=", "C1=0"),
        ("A1&\", \"&", "2, 2, 2"),
        ("A1-", "C1=-5458"),
        ("A2+1%+", "C1=4110.65"),
        ("--1-", "C1=-2047"),
        ("A1:", "C1=2"),
    ] {
        let all = on_a_small_stack(move || below_c1(&[chain(part, 8_192)]).results().unwrap());
        assert!(all[0].contains(expected), "{part}: {}", &all[0][..40.min(all[0].len())]);
    }
    for part in ["-", "+", "A1,", "A1 ", "(", "@", "2^", "NOT(", "{"] {
        let refused = on_a_small_stack(move || {
            below_c1(&[chain(part, 8_192)]).open().refused.first().cloned()
        });
        assert!(refused.is_some(), "{part}");
    }
    let percent = String::leak(format!("A1{}", "%".repeat(8_000)));
    let refused = on_a_small_stack(move || below_c1(&[percent]).open().refused.clone());
    assert_eq!(refused[0].0, wire::REFUSED_FORM);
    assert!(
        refused[0].1.starts_with("more than 4096 operators one after the other"),
        "{refused:?}"
    );
}

/// The arguments of a call as a file writes it, `NAME(…)`, or `None` where the formula is something else.
fn arguments(formula: &str) -> Option<(&str, Vec<&str>)> {
    let (name, rest) = formula.split_once('(')?;
    let is_name = |c: char| c.is_ascii_alphanumeric() || c == '.' || c == '_';
    let (mut all, mut open, mut from, mut is_quoted) = (Vec::new(), 0, 0, false);
    for (at, c) in rest.char_indices() {
        match c {
            '"' => is_quoted = !is_quoted,
            _ if is_quoted => {}
            '(' | '{' => open += 1,
            ',' if open == 0 => {
                all.push(&rest[from..at]);
                from = at + 1;
            }
            ')' if open == 0 => {
                all.push(&rest[from..at]);
                return (at + 1 == rest.len() && name.chars().all(is_name)).then_some((name, all));
            }
            ')' | '}' => open -= 1,
            _ => {}
        }
    }
    None
}

/// Every function a cell may call, within itself in each of its arguments: twelve levels are at most eight
/// times the work of six, in reading and in calculating. What asks an argument twice does 64 times the work,
/// and Excel allows 64 levels.
#[test]
fn a_call_within_a_call_is_not_twice_the_work_with_every_level() {
    const SAID: &str = include_str!("../../../spec/fixtures/REC/calculated-cells/results.tsv");
    static GRID: std::sync::LazyLock<Vec<Number>> = std::sync::LazyLock::new(|| {
        let row = |row: u32| (1..=15).map(move |col| (row, col, f64::from(row * col + 1)));
        (1..=20).flat_map(row).collect()
    });
    let work = |formula: String| {
        let formulas = vec![(0, 25, 20, None, Ok(&*String::leak(formula)))];
        let book = Book { sheets: vec![("S", GRID.as_slice())], formulas, ..Default::default() };
        let before = crate::work::done();
        let mut open = book.open();
        if open.refused.is_empty() {
            // Whether it comes to anything is asked elsewhere.
            let _ = open.next(1);
        }
        crate::work::done() - before
    };
    let mut samples = std::collections::BTreeMap::new();
    // A call over a list in braces is written out for each value of it, up to a limit of its own.
    for line in SAID.lines().filter(|line| !line.contains('{')) {
        if let Some((name, args)) = line.split('\t').nth(2).and_then(arguments) {
            samples.entry((name, args.len())).or_insert(args);
        }
    }
    let functions: std::collections::BTreeSet<_> = samples.keys().map(|(name, _)| name).collect();
    assert!(functions.len() > 180, "{}", functions.len());

    let grown = |((name, _), args): (&(&str, usize), &Vec<&str>)| {
        let within = |levels: usize, at: usize| {
            (0..levels).fold(args[at].to_string(), |inner, _| {
                let mut args = args.clone();
                args[at] = &inner;
                format!("{name}({})", args.join(","))
            })
        };
        let of = |at: usize| {
            let six = work(within(6, at));
            // Nine first: what doubles twice with a level would not come back from twelve.
            let more = [9, 12].map(|levels| (levels, within(levels, at))).into_iter();
            let mut more = more.map(|(levels, formula)| (levels, work(formula)));
            more.find(|(_, looks)| *looks > 8 * six).map(|more| (within(1, at), six, more))
        };
        (0..args.len()).filter_map(of).collect::<Vec<_>>()
    };
    let samples: Vec<_> = samples.iter().collect();
    let threads = std::thread::available_parallelism().map_or(4, |n| n.get().min(16));
    let grown: Vec<_> = std::thread::scope(|scope| {
        let some = samples.chunks(samples.len().div_ceil(threads));
        let started: Vec<_> = some
            .map(|some| scope.spawn(|| some.iter().flat_map(|one| grown(*one)).collect::<Vec<_>>()))
            .collect();
        started.into_iter().flat_map(|one| one.join().expect("an answer")).collect()
    });
    assert!(grown.is_empty(), "{grown:#?}");
}

/// A name is read when a formula asks for it, and a formula that asks for too much stops reading.
#[test]
fn only_the_names_a_formula_has_room_for_are_read() {
    let work = |formula: &'static str, text: &'static str| {
        let mut book = below_c1(&[formula]);
        for i in 0..400 {
            book.names.push((String::leak(format!("n_{i}")), wire::SCOPE_WORKBOOK, text));
        }
        let before = crate::work::done();
        let refused = book.open().refused.clone();
        (crate::work::done() - before, refused)
    };
    let all: &'static str =
        String::leak((0..400).map(|i| format!("n_{i}")).collect::<Vec<_>>().join("+"));
    let long: &'static str = String::leak(format!("{}1", "1+".repeat(2_500)));
    let (one, refused) = work("n_7", long);
    assert!(refused.is_empty(), "{refused:?}");

    let (every, refused) = work(all, long);
    assert!(refused[0].1.contains("more than 8192 parts"), "{refused:?}");
    assert!(every < 4 * one, "{one}, {every}");

    // Without a sheet it cannot be used: some are read to say so, and not all 400.
    let unusable = chain("A1+", 8_000);
    let (one, _) = work("n_7", unusable);
    let (every, refused) = work(all, unusable);
    assert_eq!(refused.len(), 400);
    assert!(refused[0].1.contains("a reference without a sheet"), "{refused:?}");
    assert!(refused[399].1.contains("it was not read"), "{refused:?}");
    assert!(every < 8 * one, "{one}, {every}");
}

/// A text of more than 8,192 characters is not even parsed, in a cell or in a name.
#[test]
fn a_formula_longer_than_a_file_may_hold_is_refused_unread() {
    let mut book = below_c1(&[chain("-", 3_000_000), "long"]);
    book.names = vec![("long", wire::SCOPE_WORKBOOK, chain("1-", 3_000_000))];
    let refused = &book.open().refused;
    let kinds: Vec<u32> = refused.iter().map(|(kind, _)| *kind).collect();
    assert_eq!(kinds, [wire::REFUSED_LIMIT, wire::REFUSED_NAME]);
}

/// Names that read names add their operators up.
#[test]
fn names_in_names_are_no_deeper_than_a_formula_may_be() {
    let named = |last: usize| {
        let mut book = below_c1(&["n_0"]);
        for i in 0..last {
            let (name, next) = (format!("n_{i}"), format!("{}n_{}", "1+".repeat(1_000), i + 1));
            book.names.push((String::leak(name), wire::SCOPE_WORKBOOK, String::leak(next)));
        }
        book.names.push((String::leak(format!("n_{last}")), wire::SCOPE_WORKBOOK, "1"));
        book
    };
    let all = on_a_small_stack(move || named(3).results());
    assert_eq!(all.unwrap(), ["C1=3001"]);
    let refused = on_a_small_stack(move || named(8).open().refused.clone());
    assert_eq!(refused[0].0, wire::REFUSED_NAME);
}

/// Excel's longest text has 32,767 characters. 4 times 2^62 is 0 in 64 bits.
#[test]
fn a_text_repeated_without_end_is_an_error() {
    let all = below_c1(&["REPT(\"abcd\",2^62)", "REPT(\"a\",32768)", "LEN(REPT(\"a\",32767))"]);
    assert_eq!(all.results().unwrap(), ["C1=#VALUE!", "C2=#VALUE!", "C3=32767"]);
}

/// A deep chain takes no stack.
#[test]
fn a_chain_of_a_hundred_thousand_cells_is_followed() {
    let mut book = below_c1(&["C2+1"]);
    let last = 100_000;
    (2..last).for_each(|row| book.formulas.push((0, row, 3, None, Err(0))));
    book.formulas.push((0, last, 3, None, Ok("1")));
    let mut open = book.open();
    // It is more than one call reads and more than one calculates: the caller looks at its clock between.
    assert!(open.slices > 5, "{}", open.slices);
    let (mut all, mut calls) = (Vec::new(), 0);
    while all.len() < last as usize {
        all.extend(open.next(last).unwrap());
        calls += 1;
    }
    assert_eq!(all.last().map(String::as_str), Some("C1=100000"));
    assert!(calls > 1);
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
        unsafe {
            let status = rendlio_recalc_v1_load_formulas(e, bad.as_ptr(), bad.len(), &mut formulas);
            assert_eq!(status, OK, "{from}");
            assert_eq!(rendlio_recalc_v1_read_formulas(formulas, &mut out), ERR_WIRE, "{from}");
            // And there is nothing to calculate then.
            let status = rendlio_recalc_v1_calculate(formulas, 1, core::ptr::null(), 0, &mut out);
            assert_eq!(status, ERR_ARGUMENT, "{from}");
            rendlio_recalc_v1_destroy_formulas(formulas);
        }
    }
    unsafe { rendlio_recalc_v1_destroy(e) };
}

/// A count that stands left of the texts it counts asks for them one by one.
#[test]
fn a_text_that_comes_later_is_counted_too() {
    let mut book = below_c1(&[
        "COUNTIF(D$1:D1,\"*x*\")",
        "COUNTIF(D$1:D2,\"*x*\")",
        "COUNTIF(D$1:D3,\"*x*\")",
    ]);
    for (row, text) in (1..).zip(["A1&\"x\"", "A2&\"x\"", "A3&\"x\""]) {
        book.formulas.push((0, row, 4, None, Ok(text)));
    }
    assert_eq!(book.results().unwrap(), ["D1=2x", "C1=1", "D2=3x", "C2=2", "D3=5x", "C3=3"]);
}

/// The same in one column: a count between the texts, and a count and a lookup under all of them.
#[test]
fn a_count_between_the_texts_of_a_column_and_one_below_them() {
    let book = below_c1(&[
        "A1&\"x\"",
        "COUNTIF(C$1:C1,\"*x\")",
        "A3&\"x\"",
        "COUNTIF(C$1:C3,\"*x\")",
        "MATCH(\"5*\",C$1:C3,0)",
        "SUMIF(C$1:C3,\"?x\",A$1:A$3)",
    ]);
    assert_eq!(book.results().unwrap(), ["C1=2x", "C2=1", "C3=5x", "C4=2", "C5=3", "C6=7"]);
}
