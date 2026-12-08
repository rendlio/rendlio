"""Writes the six `REC/format-eval-certify-*` READMEs from the committed workbooks.

Run after `fs11-format-eval-certify.ps1 -Verb author`:

    pwsh -File tools/oracle-probe/fs11-format-eval-certify.ps1 -Verb verify > rows.md
    python tools/oracle-probe/fs11-format-eval-readmes.py rows.md

The per-family prose below is written by hand; the row tables are transcribed from the bytes, so a
README can never drift from the workbook it documents without this script saying so. Every table is
also re-derivable on a box with no Excel by the driver's own `read` verb, which is what produced the
input file.
"""

import io
import re
import sys
import textwrap

PREAMBLE = """# REC/format-eval-certify-{name}

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. {intro}

**Registered under:** `F-REC-format-eval` (FS-11 — "CF/defined-name expressions evaluated through
the external engine against cached values").

## Shape

One sheet, one certification row per line, and every row states its expression **twice**:

| column | holds |
|---|---|
| `A`–`D` | the row's inputs — literal, or a CELL FORMULA where the input has to be an error or a string Excel would otherwise coerce |
| `E` | the expression as an ordinary **cell formula**. Excel computed it and saved the result in this cell's `<v>`. **This is the oracle.** |
| `F` | `formulaText` — the same expression as a **string**, without the leading `=`, which is how ECMA-376 spells a `cfRule/formula` and therefore how `IRecalcEngine.PrepareExpression` is handed one |
| `G` | `functions` — what the row certifies, comma-separated. **Empty** for a row certifying an operator, or a name whose profile spelling is open |
| `H` | `verdict` — `certified` or `not-certified`, **measured** |
| `I` | `note` — what the row is for, and for a `not-certified` row what the two answers were |

`F` is repeated rather than read back out of `E`'s `f` element because FS-11 §2.4 tokenises formula
text for **detection** only: reading `f` in order to *replay* it through the engine would be
evaluation-by-Rendlio if engine code did it (§1 constraint 1). The certification suite does it, out
of a column the fixture states, and engine code never reads a fixture.

`H` is not the fixture marking its own homework. The suite asserts the **measured** agreement equals
it **from both sides** — a `certified` row that regresses is red, and so is a `not-certified` row the
engine learns to answer, which is what stops the memo's "not certified" list going quietly stale.

## Rows

{table}

## What a `not-certified` row costs

Nothing on the page and nothing silently: a function with no passing row is **absent from
`spec/recalc-profile-v1.yaml`**, so FS-11 §2.7 (c) row 1 refuses every rule that names it and the
refusal is reported. §6 rule 4 prefers that to a silent approximation. The measured numbers are in
[`docs/internal/discovery/RE-1153-certification.md`](../../../../docs/internal/discovery/RE-1153-certification.md).

## Excel verdict

**opens.** Desktop Excel **authored** these bytes, so it opening them is not a surprise; what the
`spec/excel-verdicts.json` row records is that the committed bytes are still the ones Excel wrote.
Nothing in the package is meant to be refused. Deflated rather than stored, and carrying `docProps/`,
a theme part and a calc chain — an Excel save writes all four.

## Provenance

`tools/oracle-probe/fs11-format-eval-certify.ps1 -Verb author` (rows in
`fs11-format-eval-certify-rows.ps1`), on desktop Excel 16.0.20326 under FS-13 §2.2's pinned
settings. The saved bytes **are** the fixture; nothing in this repository re-packs them.

`-Verb verify` re-derives the table above from these bytes without Excel, and cross-checks that
`E`'s formula is `F`'s text with a leading `=` — the one exception being the clock rows, where the
helper states `DATE(2026,9,11)` exactly where the expression states `TODAY()` or `NOW()`, and
substituting it back has to reproduce `E`.

**`author` is not idempotent.** An Excel save embeds the build, the save timestamp and the authoring
identity, so re-authoring changes the bytes and therefore the ledger's SHA-256. Re-author only to
change what the fixture IS.

## Assertions

`native/tests/Rendlio.Recalc.Native.Tests/FormattingProfileCertificationTests.cs`, in the **native
lane** — outside `rendlio.sln`, with no row in `spec/test-assemblies.json`. The one command that
runs it:

```bash
pwsh -File tools/recalc-shim/build.ps1
dotnet test native/native.sln
```

{in_solution}

```bash
dotnet test tests/Rendlio.Ooxml.Tests
```
"""

# The in-solution half of each README's `## Assertions` section. Spelled per family because what
# `FormatEvalCertifyFixtureTests` holds about a workbook is not the same for all six: the date
# family is the only one with a second epoch, and the operators family is the only one no
# `certifiedBy` anchor can name.
IN_SOLUTION_COMMON = (
    "`tests/Rendlio.Ooxml.Tests/FormatEvalCertifyFixtureTests.cs`, **inside `rendlio.sln`** and "
    "therefore run on every change, holds the half of the same contract that needs no formula "
    "engine: this workbook's row count and row shape — each expression stated twice and the two "
    "agreeing, a saved value in `E`, one of the two verdicts, a note — and the set of functions a "
    "`certified` row names, measured against `scopes.formatting` in "
    "`spec/recalc-profile-v1.yaml`. "
)

IN_SOLUTION_ANCHORS = (
    "It also resolves this workbook's `certifiedBy` anchors: an entry naming `#rowN` here has to "
    "land on the row that certifies that function, at the verdict `certified`."
)

IN_SOLUTION = {
    "date":
        "It also holds the 1904 declaration — `input-1904.xlsx` states the other epoch and its "
        "siblings do not — and resolves this workbook's `certifiedBy` anchors: an entry naming "
        "`#rowN` here has to land on the row that certifies that function, at the verdict "
        "`certified`.",
    "operators":
        "No `certifiedBy` anchor names this workbook and none can: its rows certify OPERATORS, "
        "which have no function identifier, and every `scopes.formatting` entry is a function.",
}

FAMILIES = {
    "logical": (
        "Thirteen logical functions over inputs that include a cached `#DIV/0!` and a cached "
        "`#N/A`, which is FS-11 §2.7 (a)'s \"a formula cell contributes its cached value only\" "
        "used as an input rather than asserted about."
    ),
    "math": (
        "Seventeen arithmetic and aggregate functions. The conditional aggregates read a shared "
        "block at `J2:K11` — ten values mixed in sign and magnitude against three unevenly "
        "repeated category labels, so a criterion matching everything and one matching nothing "
        "give different answers. Two rows use a **whole-column** reference."
    ),
    "date": (
        "Thirteen date functions, plus the clock binding. **`input-1904.xlsx` is the same "
        "measurement under FS-01 §4.4's other epoch** and carries the twelve rows whose answer "
        "moves with it; the two files' serials differ by exactly 1,462.\n\n"
        "The `TODAY()` and `NOW()` rows are the only rows in any of these fixtures where `E` and "
        "`F` differ, and they differ in one stated way: the helper states `DATE(2026,9,11)` "
        "literally where the expression states the clock call, so the saved value is "
        "date-independent and a run at `--reference-date 2026-09-11` agrees with it. That is "
        "FS-11 §2.7 (d)'s binding measured rather than assumed."
    ),
    "text": (
        "Fourteen text functions, with five `TEXT` format rows chosen for the parity risk FS-02's "
        "own number-format engine carries: an ISO date, a fixed-decimal, a thousands separator, an "
        "explicit `[$-409]` locale id and a percent."
    ),
    "lookup": (
        "Nine lookup and reference functions over four blocks laid out for four shapes: a sorted "
        "vertical table (`J2:L11`), an **unsorted** one (`N2:O6`) for the approximate-match edge "
        "row, a horizontal one (`Q1:U2`) for `HLOOKUP`, and a **descending** column (`W2:W11`) for "
        "match type `-1`.\n\n"
        "The `ROW()` and `COLUMN()` rows carry no argument, so their answer **is** the origin — "
        "which makes them the two rows that pin where the expression was anchored rather than "
        "what it computed."
    ),
    "operators": (
        "Every operator FS-11 §2.7 reaches, and the coercions §2.7 (a) declines to invent: what a "
        "**Blank**, a **boolean**, a **numeral-as-text** and a **cached error** do inside "
        "arithmetic, concatenation and comparison — \"the engine's semantics, which §6 rule 1's "
        "certification fixtures settle function by function against the value Excel saved\".\n\n"
        "**Every row here certifies an operator, so the `functions` column is empty throughout and "
        "this family adds nothing to `scopes.formatting`.** What it adds is evidence: three of its "
        "rows are the measured coercion divergences the memo records."
    ),
}


def wrap(prose):
    """Wraps one paragraph the way the prose around it is wrapped, at a hundred columns."""
    return "\n".join(
        textwrap.wrap(prose, width=100, break_long_words=False, break_on_hyphens=False))


def tables(path):
    text = io.open(path, encoding="utf-8").read()
    found = {}
    for block in text.split("### ")[1:]:
        header, _, body = block.partition("\n")
        match = re.search(r"format-eval-certify-([a-z]+)[\\/]input(-1904)?\.xlsx", header)
        if not match:
            raise SystemExit("unrecognised header: " + header)
        rows = [line for line in body.splitlines() if line.startswith("|")]
        key = match.group(1) + ("-1904" if match.group(2) else "")
        found[key] = "\n".join(rows)
    return found


def main():
    found = tables(sys.argv[1])
    for name, intro in FAMILIES.items():
        table = found[name]
        if name == "date":
            table += (
                "\n\n### `input-1904.xlsx` — the same rows under the 1904 date system\n\n"
                + found["date-1904"]
            )

        io.open(
            "spec/fixtures/REC/format-eval-certify-%s/README.md" % name,
            "w",
            encoding="utf-8",
            newline="\n",
        ).write(PREAMBLE.format(
            name=name,
            intro=intro,
            table=table,
            in_solution=wrap(
                IN_SOLUTION_COMMON
                + IN_SOLUTION.get(name, IN_SOLUTION_ANCHORS)),
        ))
        print("wrote", name)


if __name__ == "__main__":
    main()
