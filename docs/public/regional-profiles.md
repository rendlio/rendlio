# Matching a particular machine's Excel

Rendlio Sheets renders the same workbook to the same bytes on every machine. Excel does not. If you
are comparing a Rendlio Sheets PDF against one somebody exported from Excel and the two differ in
small, systematic ways — dates, currency symbols, the shape of a font — this page is why, and what
to do about it.

Two inputs control it, and both are flags:

| What differs | Flag |
|---|---|
| the date, time and currency **format codes** Excel composes from the exporting machine's regional settings | `--regional-profile` |
| the **fonts** that machine had installed | `--fonts-dir` |

## Why Excel's own export is machine-dependent

Excel does not store one code for every built-in number format. Thirteen of them it *composes*,
at display time, from the settings of whatever machine is showing the workbook:

- **ids 5–8, 42 and 44** carry the machine's **currency symbol**;
- **ids 14–17 and 20–22** come from its **short-date and time patterns**.

So the same `.xlsx`, opened on two machines, prints two different date strings — with no change to
the file at all. That is measured rather than assumed: varying four settings on a live Excel moved
exactly those thirteen ids and nothing else.

Rendlio Sheets cannot read your machine. That is deliberate: a renderer whose output depended on the
box it ran on could not be diffed, cached, or reproduced in CI, and this one is built so that the
same input and the same options give the same bytes everywhere. So by default it uses one fixed
string per id — and **says so**, in the compatibility report, under code `W2112`:

```
W2112  Built-in numFmtId 14 has no single code; pinned to 'm/d/yyyy'
```

That is the report telling you, at the moment of the decision, that a choice was made you might want
to make differently. It is a note (`info`) and not a fault: a workbook whose only finding is this one
ends with exit code **0**.

## Making it differently: `--regional-profile`

A **regional profile** is that machine's settings, handed over as a value:

```bash
rendlio sheets convert report.xlsx -o report.pdf --regional-profile de-CH
```

Now ten of those thirteen ids are composed rather than pinned — all but 15, 16 and 17, which
"One thing a profile does not fix yet" below explains — and the report says *that* instead, under
`W2113`:

```
W2113  Built-in numFmtId 14 composed from regional profile 'de-CH' as 'dd.mm.yyyy'
```

This is a note too, and neither of the two changes the exit code. The date itself still can: it now
has another width, and a date that only just misses its column is reported with exit code **1**.

### The shipped profiles

`en-US`, `en-GB`, `de-DE`, `de-CH`, `fr-FR`, `fr-CH`, `it-IT`, `es-ES`, `nl-NL`, `ro-RO`, `ja-JP`,
`zh-CN`, and `en-US-dash`.

`rendlio sheets convert --regional-profile <name>` takes any of them. A profile also carries a
culture, and supplies it to `--culture` when you do not pass one, so `--regional-profile de-CH`
formats month names and digit groups as `de-CH` too.

> **`ro-RO` needs `--culture`.** Rendlio Sheets carries a snapshot of 26 locales for month names and
> separators, and Romanian is not yet one of them. `--regional-profile ro-RO` on its own is refused
> rather than quietly rendering month names from some other locale; pass `--culture` with a
> supported tag alongside it.

### The shipped profiles are stock locales, not machines

**This is the part that catches people out.** Every shipped profile is a *stock* answer for a
locale. A given machine is not obliged to agree with it, and often does not — the box these
measurements were taken on is an `en-US` machine whose short date is `dd/MM/yyyy`, which no stock
`en-US` reading would predict.

So a preset is the right first try and the wrong last word. `de-CH` here is `dd.MM.yyyy` and `CHF`,
which prints `11.09.2026`; a Swiss machine set to a two-digit year and `SFr.` prints `11.09.26`.
Both are real Excels.

### Matching one machine exactly

Ask for four values from the machine that exported the Excel PDF you are matching — they are in
**Settings → Time & language → Language & region → Regional format → Change formats**, or in one
PowerShell line:

```powershell
Get-ItemProperty 'HKCU:\Control Panel\International' |
  Select-Object sShortDate, sShortTime, sTimeFormat, sCurrency, sDate, sTime, sLongDate
```

Then write them into a profile file. Start from the nearest shipped one — each lives in the
repository under `spec/regional-profiles/` — and change what differs:

```json
{
  "name": "acme-zurich",
  "culture": "de-CH",
  "lcid": 2055,
  "shortDate": "dd.MM.yy",
  "longDate": "dddd, d. MMMM yyyy",
  "shortTime": "HH:mm",
  "longTime": "HH:mm:ss",
  "dateSeparator": ".",
  "timeSeparator": ":",
  "listSeparator": ";",
  "decimalSeparator": ".",
  "groupSeparator": "'",
  "currencySymbol": "SFr.",
  "currencyPositivePattern": 2,
  "currencyNegativePattern": 2,
  "am": "AM",
  "pm": "PM",
  "firstDayOfWeek": 1
}
```

and pass the path:

```bash
rendlio sheets convert report.xlsx -o report.pdf --regional-profile ./acme-zurich.json
```

Notes on the fields:

- **The patterns are what the machine *shows*.** Write `M-d-yy`, not `M/d/yy` plus a separator —
  Windows stores the two apart and substitutes at display time, and a profile records the result.
- **`shortDate`, `shortTime`, `longTime` and `currencySymbol` are what compose a format code
  today.** The rest are recorded because a profile is a record of a machine and a partial record is
  one nobody can re-take a reading against.
- **Fields with no measured rule are refused, not guessed.** An era designator (`ggyy/MM/dd`), a
  one- or three-character year, a time pattern with no hour: each is a usage error naming the field,
  because rendering a date composed from something nobody measured is exactly what this product does
  not do.
- **The full contract is `schemas/regional-profile.v1.schema.json`, and it is enforced.** Rendlio
  Sheets ships that document inside the CLI and holds your file to every rule in it — the field set,
  the lengths, the ranges, and the one `pattern` — which is read in ECMA-262, the dialect JSON
  Schema defines `pattern` against, so a name another validator of that same document rejects (one
  ending in a line break, say) is rejected here too. A file that breaks a rule is refused with exit
  3 naming the field and the rule, before anything is rendered. An empty `shortDate` is the reason: accepted, it would compose
  the built-in date format to the empty string, and your dated cells would come out **blank** under a
  line in the report saying a machine asked for it.

### One thing a profile does not fix yet

Built-in ids **15, 16 and 17** — `d-mmm-yy`, `d-mmm`, `mmm-yy` — follow the machine too, but *how*
they follow it has not been measured: on the box that was measured, the short date separated with
`/` and those three used `-`. Rather than guess a second rule on top of the first, Rendlio Sheets
leaves those three on their fixed string and keeps reporting them as `W2112`. If your workbook uses
one, you will still see that line with a profile in force, and it is telling the truth.

## The other half: `--fonts-dir`

The same argument applies to fonts. Excel drew your PDF with the fonts that machine had; Rendlio
Sheets draws with a bundled, licence-clean set unless you tell it otherwise, and reports every
substitution it makes rather than performing one silently.

```bash
rendlio sheets convert report.xlsx -o report.pdf \
  --regional-profile ./acme-zurich.json \
  --fonts-dir ./acme-fonts
```

`--fonts-dir` is repeatable and is searched before the bundled set. `rendlio sheets fonts list`
prints what resolved, and from where, so a substitution you did not expect is one command away
rather than a visual hunt. `--use-system-fonts` adds the host's own fonts; it is off by default,
because a render that silently picked up whatever was installed on the build agent would not be
reproducible.

## Reading the result

Ask for the report and diff two runs:

```bash
rendlio sheets convert report.xlsx -o report.pdf --report report.json --regional-profile de-CH
```

- `options.regionalProfile` echoes the profile as `<name>@<digest>` — the digest is over the
  profile's contents, so editing a file without renaming it is visible, and two people running "the
  same profile" can check that they really were.
- `warnings` carries one `W2113` per composed id, naming the code it composed.
- Anything still reported as `W2112` is an id a profile cannot answer.

## What this does not claim

Rendlio Sheets does not read your machine, and a profile does not make it do so — it makes *you*
state the machine, once, as a value. Two runs with the same profile produce the same bytes on every
computer, which is the property the fixed strings were protecting and which a profile keeps.
