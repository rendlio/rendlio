# SEC/sandbox-options

**Exercises:** FS-12 §16 — sandbox mode (`RENDLIO_SANDBOX=1`) and its option deny-list, plus
§12.4 (font trust under the sandbox) and FS-11 §3.8 (`--recalculate` validation). Threat **T12**
(font parsing attack) on the font half; the recalc half removes the external engine from a
sandboxed run's attack surface entirely.

**Registered under:** `F-SEC-sandbox` (FS-12 — "sandbox mode (RENDLIO_SANDBOX=1)").

**Expected outcome:** **W8112**, `result.status = "invalid-input"`, **exit 3**, no output — once
for a fonts-dir flag and once for `--recalculate=strict-v1`.

## Intent

The other SEC fixtures are hostile files. This one is not: the workbook is a plain, structurally
sound package and the hostility is in the **options**. That is what FS-12 §16 guards — a host
that puts Rendlio in front of untrusted uploads and then hands it a font directory or the
strict-v1 recalculation engine has widened the attack surface the sandbox exists to close, and
the run must be refused before the input is opened.

Four refusals are asserted, because §16 denies the capability rather than one spelling of it:

| Option | Denied by | Why |
|---|---|---|
| `--fonts-dir <path>` | §16.1, §12.4 | A font file is parsed by HarfBuzz/Skia; a sandbox admits only the bundled OFL faces |
| `RENDLIO_FONTS_DIR=<path>` | §16.1, §12.4 | Same capability, reached through the environment (FS-06 §1 step 1) |
| `--recalculate=strict-v1` | §16.3 | Hands formula text to an external native engine (FS-11 §3.8) |
| `RENDLIO_RECALCULATE=strict-v1` | §16.3 | Same, through the environment |

`--use-system-fonts` is on the deny-list too (§16.2) but is not asserted here as an abort: the
W-code for an *explicitly passed* flag is FS-12 **OPEN-8**. The capability itself — system font
enumeration — is off under the sandbox either way, and that is asserted in
`SandboxPolicyTests.Only_bundled_fonts_are_loadable_in_sandbox_mode`.

**Why the value matters for one row and not the others.** `--recalculate` is not disabled;
`strict-v1` is. `--recalculate=off` is the only M1 mode and a sandbox that refused it would
refuse every conversion, so W8112 names `--recalculate=strict-v1` rather than `--recalculate`.

## Provenance

The workbook is the benign control package built by
`tests/Rendlio.Harness/HostileFileFactory.cs` (`BuildBenign`, reached through
`Build("SEC/sandbox-options")`) over `tests/Rendlio.Harness/ZipBuilder.cs`, with fixed
1980-01-01 entry timestamps —
byte-for-byte the package the other SEC fixtures use as their control. Deliberately unremarkable:
the input has to be beyond reproach for a W8112 in this fixture's tests to be the deny-list's
doing and nothing else, which
`SandboxOptionsFixtureTests.The_fixture_workbook_is_beyond_reproach` asserts by walking it clean
through the FS-12 §3 guards.

Regenerate with:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

## Assertions

`tests/Rendlio.Ooxml.Tests/SandboxOptionsFixtureTests.cs`:

- `The_option_is_refused_with_W8112_at_exit_3` — all four rows above: W8112 at error severity,
  `invalid-input`, exit 3, and the message naming the option as §16 spells it.
- `Each_refused_option_is_reported_on_its_own` — both denied options in one run produce two
  W8112 warnings, not one; still exit 3.
- `The_refused_run_reads_no_part_of_the_workbook_and_writes_nothing` — the refusal precedes the
  conversion, so there is no output to clean up (FS-12 §10).
- `The_same_options_are_accepted_and_the_fixture_converts_outside_sandbox_mode` — the control:
  away from `RENDLIO_SANDBOX=1` both options are ordinary supported options (§12.3).
- `Recalculate_off_converts_the_fixture_under_the_sandbox` — the sandbox hardens the run, it does
  not stop it.
- `The_fixture_workbook_is_beyond_reproach`, `The_committed_fixture_still_matches_its_generator`.

`tests/Rendlio.Ooxml.Tests/SandboxPolicyTests.cs` pins the policy itself: the deny-list table,
the read-once flag, the two font capabilities, and the 60 s timeout §16 item 5 tightens.

## Open decisions this fixture feeds

FS-12 **OPEN-8** — whether an explicitly passed `--use-system-fonts` under the sandbox is a
W8112 usage error (what ships) or a silently ignored no-op. When it is settled, this fixture
gains or loses a fifth asserted row.

## Expectation once the option surface exists

Unchanged, driven through the real thing: FS-10's parser resolves the options, `SandboxPolicy`
refuses them, and the assertions move from the modelled run in
`SandboxOptionsFixtureTests.Run` to `rendlio sheets convert` invocations with `RENDLIO_SANDBOX=1` set —
plus the FS-12 §10 assertion that no output file and no `.rendlio-partial` remains.
