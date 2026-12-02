# LAY/wrap-dictionary-script

**Exercises:** FS-03 §8.5's **closing paragraph** — "a cell that **needed a soft break** … and whose
text carries an `SA`-derived character records `F-TXT-linebreak` as `approximated`, with a `detail`
naming the script". The deviation is FS-06 §12's: UAX #14 gives Thai, Lao, Khmer, Burmese and their
neighbours class `SA` and leaves their line breaking to a dictionary this engine does not have and
will not read the host's (FS-00 §3 R4), so LB1's stated default applies and a run of one of them
offers **no interior break opportunity**. §12 puts the entry at the point of use because a report
entry needs a location and that front is handed a bare string; FS-03 §8.5 step 2 is that point.

**Registered under:** `F-TXT-linebreak` (FS-06 — "UAX#14 line-break opportunities for wrapping").
This is the id's **first and only occurrence site**: nothing else in the tree records it.

**Warning codes:** none. FS-00 §8 closes the W5xxx set that would own this and FS-03 §16 has no row
for it, so FS-00 §15 rule 2 bans inventing one — "a module whose warning table has no row for the
shape owes no warning". The occurrence is the whole of what FS-00 §3 R2 asks for.

## Intent

One A4 portrait sheet, four twenty-character columns (108.75 pt, `wIn` = 105.75 pt) and one 60 pt row
— four default rows, so the tallest block here sits inside its cell and only the run no fill can
narrow carries §8.10's wrapper.

| cell | text | what it pins |
|---|---|---|
| `A1` | four Thai words, **no space** | the arm the entry exists for: one break unit, placed alone, overflowing and clipped — a break **needed** and not available |
| `B1` | the same four words, **spaces between them** | the other arm: the fill divides and every line fits, and the division is still only at the spaces |
| `C1` | one Thai word, narrower than the column | **the control for "needed, not took"** — same script, no break needed, nothing reported |
| `D1` | `wrap-greedy`'s Latin prose | the ordinary control — the fill divided it three ways and it carries no dictionary script, so nothing is reported |

**Both controls are load-bearing and neither is decoration.** Drop `C1` and the trigger could read
"the text carries the script"; drop `D1` and it could read "the fill divided something". Each would
pass every other assertion in this directory. The one assertion that sees them is the aggregate:
`F-TXT-linebreak` is recorded **twice**, at `A1` and `B1`, and FS-09 §6 keeps every location — so a
third occurrence names the control it came from.

## The text, and why it is real Thai

`A1` and `B1` are built from four ordinary words:

| word | code points | gloss |
|---|---|---|
| สวัสดี | U+0E2A U+0E27 U+0E31 U+0E2A U+0E14 U+0E35 | *sawatdi*, "hello" |
| ชาวโลก | U+0E0A U+0E32 U+0E27 U+0E42 U+0E25 U+0E01 | *chao lok*, "world" |
| ภาษาไทย | U+0E20 U+0E32 U+0E29 U+0E32 U+0E44 U+0E17 U+0E22 | *phasa thai*, "the Thai language" |
| ประเทศไทย | U+0E1B U+0E23 U+0E30 U+0E40 U+0E17 U+0E28 U+0E44 U+0E17 U+0E22 | *prathet thai*, "Thailand" |

Real words rather than a string of consonants, because **FS-06 OPEN-16 (b)'s rig task is to print
`A1` and read off where desktop Excel broke it** — and Excel's dictionary has nothing to find in text
that spells nothing. `A1` carries no space between them, which is how Thai is written and is the
whole reason UAX #14 needs a dictionary for it. `B1` puts a space between each pair, which is *not*
ordinary Thai orthography: it is there so one cell of this sheet reaches §8.5's trigger through a
break the fill **took** rather than one it needed and could not find.

The generator declares them as `\u` escapes (`WrapShrinkFixtures.DictionaryRun` and its two
neighbours) for the reason `TXT/linebreak-uax14` declares its no-break space that way: what a fixture
means has to be a property of its declaration and not of what a font drew in someone's terminal.

## No bundled face covers Thai, and that is not a flaw in this fixture

FS-06 §2 bundles seven families; none has a Thai `cmap` entry, and §10 rules out bundling a
face that would (the same argument that keeps CJK out). So every Thai code point here reaches the
page as gid 0 — `.notdef` — through §6.2's font itemization, and the run's report carries **W5003**
(the fallback substitution) and **W5004** (no glyph even in the last resort) beside the W5002 every
`LAY/` fixture's Calibri raises. Those are FS-06's rows and are expected; no `W3xxx` is raised by
anything on this sheet.

**The deviation this fixture is about is not a glyph deviation.** Where a line may break is a
property of the *characters*, which `LineBreaker` reads from committed tables and answers correctly
whether or not a face can draw them — `LineBreaker.DictionaryScripts` is asked of the string. What
the missing face does affect is the *widths*, and those are what decide whether `A1` overflows: at
Carlito's `.notdef` advance of 5.5751953125 pt each, `A1`'s 28 code points are **156.106 pt** in a
105.75 pt box. That number is deterministic (a committed face, a fixed size) and it is an outcome,
not an input — this README states it as measured, and it moves if the bundled faces do.

`TXT/cjk-detect` is the standing precedent for a fixture whose subject is reached through gid 0.

## What the page came out as

| cell | lines | advance(s), pt | inside `wIn` = 105.75? |
|---|---|---|---|
| `A1` | 1 | 156.106 | **no** — clipped by §8.10 |
| `B1` | 2 | 71.876, 91.690 | yes |
| `C1` | 1 | 33.451 | yes |
| `D1` | 3 | 94.058, 105.407, 23.241 | yes |

`A1`'s clip is the page's **only** cell clip, which is the same sentence as "B1, C1 and D1 all
provably fit" (§8.10 wraps only what does not). `B1`'s two lines each end at a space and never inside
a word — that is the assertion, rather than the line count, because *where* the fill broke is the
fact a count cannot carry.

## Why a fixture of its own rather than a cell in `wrap-greedy`

Three reasons, in this order.

1. **Two rig tasks, two workbooks.** `wrap-greedy` is FS-03 OPEN-40's probe and its README is written
   as one; this sheet is FS-06 OPEN-16 (b)'s, whose task is a different print and a different
   question. `wrap-hard-lf` and `wrap-greedy` are already two files rather than two sheets for
   exactly that reason.
2. **`wrap-greedy` states that it has no face concern** — "one font, Calibri 11, because neither
   section's rule is about a face". A cell drawing 28 `.notdef` boxes and raising W5003/W5004 would
   make that sentence false.
3. Its golden's op count is quoted in its own README (`3 + 3 + 1 + 3 + 3 + 3`), and adding a cell
   would move a number several paragraphs there depend on.

## Open decision

**FS-06 OPEN-16 (b)** — "a Thai run offers no interior opportunity at all, so a wrapped Thai cell
overflows where Excel — which ships a dictionary — very likely wraps. Same rig, a Thai sentence in a
narrow column." `A1` is that sentence in that column.

Whatever the rig returns, this engine will not follow it by reading the host's ICU (FS-00 §3 R4).
What the answer decides is whether the `approximated` entry §12 obliges is the right **remedy**, or
whether a bundled break table for those scripts earns its bytes. It does not decide whether the
deviation is reported — that is settled by FS-00 §10 — so this fixture is not blocked on it, and
**only the discovery PR amends FS-06's OPEN-16 row**. Nothing here encodes a measured answer about
Excel's wrapping.

## What this fixture does *not* exercise, and why

**§8.5 step 2's own arithmetic.** The greedy fill, the indent that narrows it, the hard break before
it and §8.2's two M4 rows reaching it are `wrap-greedy`'s and `wrap-hard-lf`'s. `D1` is here as a
control and not as a second copy of them.

**A display of more than one piece.** Every cell here is an `inlineStr` under `numFmtId 0`, so the
fill is asked about one string per cell. FS-03 OPEN-41's several-piece question is
`CellContentLayoutTests`'.

**Everything the other layers draw.** No borders, no fills, no gridlines, no header/footer and no
theme part (`spec/fixtures/README.md` §3) — the golden here is of §12's layer 6 and its clip alone,
so the layers §7 and §9 own contribute nothing to it.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `WrapShrinkFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/WrapShrinkFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Six parts (one worksheet), no theme part, Normal font Calibri 11, packed **stored**
(§4); the committed bytes are compared against the generator on every run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~WrapShrinkFixtureRegeneration
```

Re-probe `spec/excel-verdicts.json` afterwards.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. The package is the same shape its three `LAY/` siblings
carry, from the same generator; its only unusual content is Thai text inside an `inlineStr`, which is
ordinary XML and ordinary UTF-8. Nothing in it is out of contract.

## Assertions

`tests/Rendlio.Layout.Tests/WrapShrinkFixtureTests.cs`:

1. `F-TXT-linebreak` is one aggregate, `approximated`, count **2**, at `Dictionary!A1` and
   `Dictionary!B1` and nowhere else — and its `detail` names `Thai`. No `W3xxx` anywhere on the page.
2. `A1` is one op wider than `wIn`, and its cell is the page's only clip.
3. `B1`'s lines reassemble to the stored string, each fits `wIn`, and each but the last ends at a
   space.
4. `C1` is one op inside `wIn`; `D1` is three ops inside it that reassemble to the stored prose — and
   `F-LAY-wrap` is still one `rendered` row with no detail, because §8.5's own rule was followed
   throughout.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: one page
holding §12's layer 1, its body clip frame, layer 6 — seven `text` ops, being `1 + 2 + 1 + 3` — and
one `save`/`clipRect`/`restore` around `A1`. Layers 2 (§7's gridlines) and 5 (§9's borders) are
implemented; this workbook declares neither printed gridlines nor a border, so they contribute
nothing here. Layer 3 (§12's cell fills) is implemented as well, and this workbook declares no
filled cell, so it contributes nothing here. Layer 4 — FS-04's CF geometry — is still its own
child's, and it will regenerate this golden when it lands. Layer 7 — §14's drawing frames — is
wired, and draws nothing here: no painter is composed at this milestone, and this workbook anchors
no frame.

**It will also be regenerated by anything that moves the bundled faces' advances**, including a
future face that actually covers Thai: every width above is the outcome of a shaping, not a number
this fixture states. A face with real Thai glyphs would change the widths and could change `B1`'s
division — what it would not change is that the run has no interior opportunity, which is what the
`approximated` entry is about.
