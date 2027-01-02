//! The brackets of a table reference, as a file writes them.
//!
//! What stands between them is the name of a column to the letter. `[Price, net]`, `[Q1:Q2]`, `[Sold!]`,
//! `[@Amount]` and `[ Amount]` are one column each, with the comma, the `@` and the blank in its name; a
//! `#` at the front makes it a part of the table, and only brackets within the brackets divide it into
//! several. The parser reads what the formula bar shows: there `[@Amount]` is the cell of this row, and a
//! comma or a colon stands between two things. It also takes `[Amount]`, which names no table, for the
//! table `Amount`.
//!
//! Only beside another part of the reference may a name stand without brackets of its own: a program that
//! puts `[#This Row],` in the place of each `@` writes `[[#This Row],Amount]`. The blanks at its ends are
//! not part of it there.
//!
//! So the parser is given each reference in the one form that both read alike: `[[#Data],[Price', net]]`.
//! Measured in Excel 16.0.20625 on 2027-01-02, over 1,100 workbooks with one such formula each.

use std::borrow::Cow;

/// Stands for the `!` in the name of a column, where the parser sees the end of the name of a sheet. No
/// file holds this sign or the next: XML has neither.
const EXCLAMATION: char = '\u{FFFE}';

/// Stands around a name with a blank at one of its ends, which the parser would cut off.
const FENCE: char = '\u{FFFF}';

/// `text` with the table references in it as the parser reads what Excel reads.
pub fn to_the_letter(text: &str) -> Cow<'_, str> {
    if !text.contains('[') {
        return Cow::Borrowed(text);
    }
    let (mut out, mut rest) = (String::with_capacity(text.len() + 16), text);
    while let Some(at) = rest.find(['"', '\'', '[']) {
        let (before, from) = rest.split_at(at);
        out.push_str(before);
        rest = from;
        let quote = from.chars().next().filter(|c| *c != '[');
        // A doubled quotation mark ends one text and begins the next, which comes to the same.
        let length = quote.map_or_else(|| closed(from), |c| from[1..].find(c).map(|end| end + 2));
        let Some(length) = length else {
            break;
        };
        let (piece, after) = from.split_at(length);
        // `[1]Sheet1!A1` and `[1]!Name` are in another workbook.
        let is_table = quote.is_none() && !after.starts_with(goes_on_as_a_name);
        match is_table.then(|| parts(&piece[1..length - 1])).flatten() {
            Some(said) => out.push_str(&said),
            None => out.push_str(piece),
        }
        rest = after;
    }
    out.push_str(rest);
    Cow::Owned(out)
}

/// The name of a column that the parser has read out of [`to_the_letter`], as the file has it.
pub fn name_in(parsed: &str) -> String {
    parsed.trim_matches(FENCE).replace(EXCLAMATION, "!")
}

fn goes_on_as_a_name(c: char) -> bool {
    !c.is_ascii() || c.is_ascii_alphanumeric() || matches!(c, '!' | '_' | '.' | '\\' | '?')
}

/// How long the brackets are that `text` begins with. A `'` takes the meaning from the sign behind it.
fn closed(text: &str) -> Option<usize> {
    let (mut open, mut is_literal) = (0, false);
    for (at, c) in text.char_indices() {
        match c {
            _ if is_literal => is_literal = false,
            '\'' => is_literal = true,
            '[' => open += 1,
            _ if open == 0 => return None,
            ']' if open == 1 => return Some(at + 1),
            ']' => open -= 1,
            _ => {}
        }
    }
    None
}

/// The brackets with what stands between them, one part after the other, or `None` where the parser can be
/// left alone with it: `[]`, `[#All]`, and what Excel does not open.
fn parts(content: &str) -> Option<String> {
    if content.is_empty() || content.starts_with('#') {
        return None;
    }
    let mut rest = content.trim_ascii();
    if !rest.starts_with('[') {
        return Some(format!("[[#Data],[{}]]", spelled(content)?));
    }
    let (mut said, mut has_rows) = (String::new(), false);
    loop {
        let (part, after) = rest.split_at(closed(rest).or_else(|| without_brackets(rest))?);
        let inner = match part.strip_prefix('[') {
            Some(inner) => &inner[..inner.len() - 1],
            None => part.trim_ascii(),
        };
        if inner.starts_with('#') {
            has_rows = true;
            said.push_str(part);
        } else {
            said.push_str(&format!("[{}]", spelled(inner)?));
        }
        let mut after = after.trim_ascii_start().chars();
        let Some(between) = after.next() else {
            break;
        };
        said.push(between);
        rest = after.as_str().trim_ascii_start();
    }
    Some(format!("[{}{said}]", if has_rows { "" } else { "[#Data]," }))
}

/// How long the name is that `text` begins with and that has no brackets of its own: up to the next colon or
/// comma. `None` where it is empty, or has another sign of ASCII in it than letters, digits, blanks and `|`:
/// Excel does not open the file, for a `_` or a `.` neither.
fn without_brackets(text: &str) -> Option<usize> {
    let length = text.find([':', ',']).unwrap_or(text.len());
    let name = text[..length].trim_ascii();
    let is_plain = |c: char| !c.is_ascii() || c.is_ascii_alphanumeric() || matches!(c, ' ' | '|');
    (!name.is_empty() && name.chars().all(is_plain)).then_some(length)
}

/// The name of a column with a `'` before every sign that means something to the parser. `None` where a
/// bracket within it has none: Excel does not open the file.
fn spelled(name: &str) -> Option<String> {
    let (mut plain, mut is_literal) = (String::with_capacity(name.len()), false);
    for c in name.chars() {
        match c {
            _ if is_literal => is_literal = false,
            '\'' => {
                is_literal = true;
                continue;
            }
            '[' | ']' => return None,
            _ => {}
        }
        plain.push(c);
    }
    let fence = if plain.trim() == plain { "" } else { "\u{FFFF}" };
    let mut out = String::from(fence);
    for c in plain.chars() {
        match c {
            '!' => out.push(EXCLAMATION),
            _ => {
                if c.is_ascii_punctuation() {
                    out.push('\'');
                }
                out.push(c);
            }
        }
    }
    Some(out + fence)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_name_between_brackets_is_read_to_the_letter() {
        for (text, expected) in [
            ("SUM([Amount])", "SUM([[#Data],[Amount]])"),
            ("SUM(Sales[Amount])", "SUM(Sales[[#Data],[Amount]])"),
            ("[@Amount]*2", "[[#Data],['@Amount]]*2"),
            ("[Price, net]", "[[#Data],[Price', net]]"),
            ("[Q1:Q2]", "[[#Data],[Q1':Q2]]"),
            ("[Sold!]", "[[#Data],[Sold\u{FFFE}]]"),
            ("[ Amount]", "[[#Data],[\u{FFFF} Amount\u{FFFF}]]"),
            ("[Unit '[EUR']]", "[[#Data],[Unit '[EUR']]]"),
            ("[Tom''s]&[\"q\"]", "[[#Data],[Tom''s]]&[[#Data],['\"q'\"]]"),
            ("[Tom's]", "[[#Data],[Toms]]"),
            ("[ [Amount] ]", "[[#Data],[Amount]]"),
            ("[[Item]:[Price, net]]", "[[#Data],[Item]:[Price', net]]"),
            ("[[#This Row], [@Amount]]", "[[#This Row],['@Amount]]"),
            ("[[Amount],[#All]]", "[[Amount],[#All]]"),
        ] {
            assert_eq!(to_the_letter(text), expected, "{text}");
        }
    }

    #[test]
    fn beside_another_part_a_name_needs_no_brackets() {
        for (text, expected) in [
            ("[[#This Row],Amount]*2", "[[#This Row],[Amount]]*2"),
            ("Sales[[#Data],[#Totals],Unit Price]", "Sales[[#Data],[#Totals],[Unit Price]]"),
            ("[[#Data],Item:Amount]", "[[#Data],[Item]:[Amount]]"),
            ("[[#Data],Item:[Amount]]", "[[#Data],[Item]:[Amount]]"),
            ("[[Item]:Amount]", "[[#Data],[Item]:[Amount]]"),
            ("[[#Data],Amount,[#Totals]]", "[[#Data],[Amount],[#Totals]]"),
            ("[[#Data], \tAmount\n]", "[[#Data],[Amount]]"),
            ("[[#Data],Amount ,[#Totals]]", "[[#Data],[Amount],[#Totals]]"),
            // Only the blanks of ASCII are cut off.
            ("[[#Data],\u{A0}Größe|2 €]", "[[#Data],[\u{FFFF}\u{A0}Größe'|2 €\u{FFFF}]]"),
            ("[[#Data],\u{3000}[Amount]]", "[[#Data],\u{3000}[Amount]]"),
        ] {
            assert_eq!(to_the_letter(text), expected, "{text}");
        }
    }

    #[test]
    fn what_is_no_name_of_a_column_stays() {
        for text in [
            "A1+\"[Amount]\"&\"\"\"[b]\"",
            "'[Book.xlsx]Jan, 2026'!A1",
            "[1]Sheet1!A1",
            "[1]!Rate",
            "Sales[]",
            "[#All]",
            "Sales[#This Row]",
            "[Unit [EUR]]",
            "[[Amount]",
            "[[Amount],]",
            "[[#Data],:Amount]",
            "[[#Data],Unit_Price]",
            "[[#Data],1.5]",
            "[[#Data],#Totals]",
            "[[#Data]\u{A0},Amount]",
            "'never closed[Amount]",
        ] {
            assert_eq!(to_the_letter(text), text);
        }
    }

    #[test]
    fn a_name_comes_back_as_it_was() {
        for name in ["Sold!", " lead", "trail\u{A0}", "Price, net", "a\nb", "数量 €", " "] {
            let said = spelled(name).expect("a name").replace('\'', "");
            assert_eq!(name_in(&said), name);
        }
    }
}
