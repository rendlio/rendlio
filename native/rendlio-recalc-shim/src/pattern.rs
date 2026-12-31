//! Texts looked for with `*` and `?`, as `COUNTIF`, `MATCH` and `SEARCH` do it.
//!
//! `?` is one unit of UTF-16, so an emoji is two of them. A `~` before `*`, `?` or another `~` makes
//! the sign stand for itself, and before anything else it stands for nothing. Capital and small
//! letters are the same, and here an `ß` is not `ss`.
//!
//! The engine has three ways of its own: `COUNTIF` takes `%` and `_` for signs of a pattern too,
//! `SEARCH` finds no `~?`, and both count characters.
//!
//! Measured in Excel 16.0.20625 on 2026-12-29 (`spec/fixtures/REC/format-eval-rules`).

/// How many units of a text a pattern goes through while another criterion looks at a cell.
pub const IN_A_CELL: usize = 100;

/// A pattern, cut at its `*`. In a piece `None` is any one unit.
pub struct Pattern(Vec<Vec<Option<u16>>>);

/// The units of a text in small letters. A letter that has no single small one stays as it is.
pub fn units(text: &str) -> Vec<u16> {
    if text.is_ascii() {
        return text.bytes().map(|b| b.to_ascii_lowercase().into()).collect();
    }
    let mut units = Vec::with_capacity(text.len());
    for c in text.chars() {
        let mut small = c.to_lowercase();
        let c = match (small.next(), small.next()) {
            (Some('ς'), None) => 'σ',
            (Some(s), None) => s,
            _ => c,
        };
        units.extend_from_slice(c.encode_utf16(&mut [0; 2]));
    }
    units
}

impl Pattern {
    pub fn read(text: &str) -> Pattern {
        let mut pieces = vec![Vec::new()];
        let mut rest = text.chars().peekable();
        while let Some(c) = rest.next() {
            let piece = pieces.last_mut().expect("there is always one");
            let sign = match c {
                '*' => {
                    pieces.push(Vec::new());
                    continue;
                }
                '?' => {
                    piece.push(None);
                    continue;
                }
                '~' => match rest.next_if(|next| "*?~".contains(*next)) {
                    Some(sign) => sign,
                    None => continue,
                },
                c => c,
            };
            piece.extend(units(sign.encode_utf8(&mut [0; 4])).into_iter().map(Some));
        }
        Pattern(pieces)
    }

    /// How much work it is to hold it against `text`, in units of a text. It goes through all of them
    /// for a piece between two `*`, and the others stand at one end.
    pub fn work(&self, text: &[u16]) -> usize {
        let to_begin = 20;
        to_begin + if self.0.len() > 2 { text.len() } else { 0 }
    }

    /// Whether it is all of `text`, given in [`units`].
    pub fn is_all_of(&self, text: &[u16]) -> bool {
        let (first, others) = self.0.split_first().expect("there is always one");
        let Some((last, middle)) = others.split_last() else {
            return first.len() == text.len() && stands_at(first, text, 0);
        };
        let Some(end) = text.len().checked_sub(last.len()).filter(|end| *end >= first.len()) else {
            return false;
        };
        stands_at(first, text, 0)
            && stands_at(last, text, end)
            && follow(middle, &text[..end], first.len())
    }

    /// Where it begins in `text`, counted from 0, at `from` or after.
    pub fn find(&self, text: &[u16], from: usize) -> Option<usize> {
        let (first, others) = self.0.split_first().expect("there is always one");
        let at = place_of(first, text, from).filter(|at| *at < text.len())?;
        // What does not follow the first place does not follow a later one.
        follow(others, text, at + first.len()).then_some(at)
    }
}

fn stands_at(piece: &[Option<u16>], text: &[u16], at: usize) -> bool {
    text.get(at..at + piece.len())
        .is_some_and(|part| piece.iter().zip(part).all(|(p, u)| p.is_none_or(|p| p == *u)))
}

/// The first place in `text` where a piece stands, at `from` or after.
fn place_of(piece: &[Option<u16>], text: &[u16], from: usize) -> Option<usize> {
    let last = text.len().checked_sub(piece.len())?;
    let Some(Some(first)) = piece.first() else {
        return (from..=last).find(|at| stands_at(piece, text, *at));
    };
    let mut at = from;
    loop {
        // At most places another letter stands, and to look for one letter is quick.
        at += text.get(at..=last)?.iter().position(|unit| unit == first)?;
        if stands_at(piece, text, at) {
            return Some(at);
        }
        at += 1;
    }
}

/// Whether the pieces stand in `text` one after the other, from `from` on.
fn follow(pieces: &[Vec<Option<u16>>], text: &[u16], from: usize) -> bool {
    let after = |at, piece: &Vec<_>| Some(place_of(piece, text, at)? + piece.len());
    pieces.iter().try_fold(from, after).is_some()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_pattern_is_all_of_a_text_or_not() {
        let is_all = |p: &str, t: &str| Pattern::read(p).is_all_of(&units(t));
        for (pattern, text) in [
            ("op*", "Open"),
            ("*b", "ab"),
            ("a*b*c", "aXbYbZc"),
            ("a?b", "a_b"),
            ("*%*", "5% VAT"),
            ("x~*y", "x*y"),
            ("*~~*", "a~b"),
            ("a~b*", "ab1"),
            ("*~", "anything"),
            ("??", "😀"),
            ("*É", "caf\u{e9}"),
            ("*", ""),
            ("* ", "a "),
            ("*aab*", "aaab"),
            ("*?b*", "xab"),
            ("*KÜHL*", "Großer Kühlschrank"),
            ("*ΟΔΟΣ*", "η οδος μου"),
        ] {
            assert!(is_all(pattern, text), "{pattern} in {text}");
        }
        for (pattern, text) in [
            ("op*", "stop"),
            ("a?b", "ab"),
            ("ab*ba", "aba"),
            ("*%*", "5 kg"),
            ("x~*y", "xAy"),
            ("?", "😀"),
            ("*ss", "aß"),
            ("a*b*c", "aXcYb"),
            ("*aab*", "abab"),
            ("*abc*", "xxab"),
            ("*b*b*", "abc"),
        ] {
            assert!(!is_all(pattern, text), "{pattern} in {text}");
        }
    }

    #[test]
    fn a_pattern_is_found_where_it_begins() {
        let find = |p: &str, t: &str, from| Pattern::read(p).find(&units(t), from);
        assert_eq!(find("~?", "what?", 0), Some(4));
        assert_eq!(find("a*b", "xxaXbab", 0), Some(2));
        assert_eq!(find("a*b", "xxaXbab", 3), Some(5));
        assert_eq!(find("a*z", "aaaa", 0), None);
        assert_eq!(find("", "abc", 2), Some(2));
        assert_eq!(find("", "abc", 3), None);
        assert_eq!(find("b", "😀b", 0), Some(2));
        assert_eq!(find("Σ", "σας", 1), Some(2));
        assert_eq!(find("aab", "aaab", 0), Some(1));
        assert_eq!(find("ab", "ab", 1), None);
        assert_eq!(find("ab", "ab", 7), None);
    }

    #[test]
    fn a_pattern_goes_through_a_text_for_a_piece_between_two_stars() {
        let work = |p: &str| Pattern::read(p).work(&units(&"x".repeat(480)));
        assert_eq!(["*b*", "a*b*c", "**"].map(work), [500; 3]);
        assert_eq!(["b*", "*b", "a?*b", "a?b", "~*b*"].map(work), [20; 5]);
    }
}
