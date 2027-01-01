//! `TEXT` in a cell. What a number looks like in a format is not said here: the library that writes the
//! numbers of the cells knows every format, and the caller has it. So a value that a format is wanted for
//! is asked of the caller, and the formula is calculated again when the answer is there.

use std::cell::RefCell;
use std::collections::HashMap;

use formualizer_common::{DateSystem, ExcelErrorKind, LiteralValue};

use crate::corrections::{error, number_of, unanswered, write_number};
use crate::reading::{read, Reading};
use crate::{wire, ShimError, ERR_WIRE};

/// The name `TEXT` has in a formula that is calculated.
pub const SHOWN: &str = "RENDLIO.SHOWN";

/// How many answers are kept for the formulas after this one.
const KEPT: usize = 10_000;

#[derive(Clone, PartialEq, Eq, Hash)]
enum Value {
    /// The bits of a number.
    Number(u64),
    Text(String),
}

type Question = (Value, String);

/// What was asked and answered so far.
#[derive(Default)]
pub struct Shown {
    known: HashMap<Question, Option<LiteralValue>>,
    asked: RefCell<Vec<Question>>,
}

impl Shown {
    /// `value` in `format`, both as they stand in cells. Without an answer yet it is asked for.
    pub fn text(
        &self,
        value: &LiteralValue,
        format: &LiteralValue,
        dates: DateSystem,
    ) -> LiteralValue {
        let is_error = |v: &&LiteralValue| matches!(v, LiteralValue::Error(_));
        if let Some(e) = [value, format].into_iter().find(is_error) {
            return e.clone();
        }
        let format = match format {
            LiteralValue::Text(format) => format.clone(),
            LiteralValue::Empty => String::new(),
            LiteralValue::Boolean(_) => return unanswered("a format that is a truth value"),
            other => number_of(other).map_or_else(String::new, write_number),
        };
        let number = |n: f64| Value::Number((n + 0.0).to_bits());
        let value = match value {
            LiteralValue::Boolean(b) => Value::Text(if *b { "TRUE" } else { "FALSE" }.to_string()),
            LiteralValue::Empty => number(0.0),
            LiteralValue::Text(text) => match read(text, dates) {
                Reading::Number(n) => number(n),
                Reading::No => Value::Text(text.clone()),
                Reading::Unsure => {
                    return unanswered(
                        "a number that Excel may read in a text, as a date or an amount",
                    )
                }
            },
            other => match number_of(other) {
                Some(n) => number(n),
                None => return error(ExcelErrorKind::Value),
            },
        };
        let question = (value, format);
        match self.known.get(&question) {
            Some(Some(text)) => text.clone(),
            Some(None) => unanswered("a format that TEXT is not known to write"),
            None => {
                let mut asked = self.asked.borrow_mut();
                if !asked.contains(&question) {
                    asked.push(question);
                }
                unanswered("a text not written yet")
            }
        }
    }

    /// Whether an evaluation ended because of a text that is not written yet.
    pub fn is_waiting(&self) -> bool {
        !self.asked.borrow().is_empty()
    }

    /// The questions, for the caller.
    pub fn write_to(&self, w: &mut wire::Writer) {
        let asked = self.asked.borrow();
        w.u32(asked.len() as u32);
        for (value, format) in asked.iter() {
            match value {
                Value::Number(bits) => {
                    w.raw(&[wire::TEXT_OF_NUMBER]);
                    w.raw(&bits.to_le_bytes());
                }
                Value::Text(text) => {
                    w.raw(&[wire::TEXT_OF_TEXT]);
                    w.string(text);
                }
            }
            w.string(format);
        }
    }

    /// The caller's answers, one for each question and in their order.
    pub(crate) fn learn(&mut self, blob: &[u8]) -> Result<(), ShimError> {
        if self.known.len() > KEPT {
            self.known.clear();
        }
        let asked = std::mem::take(self.asked.get_mut());
        let mut r = wire::Reader::new(blob);
        r.expect_magic(wire::MAGIC_TEXTS)?;
        if r.u32()? as usize != asked.len() {
            return Err("not as many texts as were asked for".into());
        }
        for question in asked {
            let answer = match r.u8()? {
                wire::TEXT_WRITTEN => Some(LiteralValue::Text(r.string()?)),
                wire::TEXT_IS_ERROR => Some(error(ExcelErrorKind::Value)),
                wire::TEXT_UNKNOWN => None,
                other => {
                    let message = format!("unknown kind of text {other}");
                    return Err(ShimError { code: ERR_WIRE, message });
                }
            };
            self.known.insert(question, answer);
        }
        if !r.at_end() {
            return Err("trailing bytes after the texts".into());
        }
        Ok(())
    }
}
