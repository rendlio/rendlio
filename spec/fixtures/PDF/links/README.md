# PDF/links

**Exercises:** FS-07 §4.1 — the link areas of a page; §7 row 8, which allows no other annotation; §8.3, where their
objects stand.

**Registered under:** `F-PARSE-hyperlinks` (FS-01).

## Intent

Three pages of different sizes, so that an area or a jump that is turned over with the wrong page height is seen.

| page | links |
|---|---|
| 1 | a web address with `?`, `&` and `#`; a mail address with parentheses, which a PDF string has to escape; a jump forward to page 2; over half of that one a second web address, which lies on top |
| 2 | a jump back to the beginning of page 1 |
| 3 | none, and so no `/Annots` |

## Files

| file | role |
|---|---|
| `input.ir.json` | the input, a hand-written `DocumentIr` 1.1 in the canonical form of FS-08 §6 |
| `expected.pdf.sha256` | the SHA-256 of the PDF, the same on Windows and Linux; `PDF/deterministic-double-run` says what that pin is |

`LinkAnnotationTests` reads the entries of every annotation out of the finished file. The PDF/A-2b form of the same
input is one of the documents `tools/verapdf-gate` checks.
