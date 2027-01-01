# SEC/sandbox-options

**Exercises:** FS-12 §16 — sandbox mode (`RENDLIO_SANDBOX=1`) and its option deny-list, plus
§12.4 (font trust under the sandbox) and FS-11 §3.8 (`--recalculate` validation). Threat **T12**
(font parsing attack) on the font half; the recalc half removes the external engine from a
sandboxed run's attack surface entirely.

**Registered under:** `F-SEC-sandbox` (FS-12 — "sandbox mode (RENDLIO_SANDBOX=1)").

**Expected outcome:** **W8112**, `result.status = "invalid-input"`, **exit 3**, no output — once
per refused option, for a fonts-dir flag and for `--recalculate=strict-v1`, in both the modelled
run and a real `rendlio sheets convert` invocation.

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
| `--recalculate=auto`, `RENDLIO_RECALCULATE=auto` | §16.3 | The same for a workbook without saved results |

`--use-system-fonts` is on the deny-list too (§16.2), and the W-code for an *explicitly passed*
flag is FS-12 **OPEN-8**. The deny-list refuses it, fail-closed, and the CLI rows below pin **that
shipped fallback** rather than the open question — which is why it is not one of the four rows
above: the four are refusals §16 states, and this one is a reading of §16 that OPEN-8 may
still overturn. The capability itself — system font enumeration — is off under the sandbox
either way, and that is asserted in
`SandboxPolicyTests.Only_bundled_fonts_are_loadable_in_sandbox_mode`.

**Why the value matters for these rows and not the others.** `--recalculate` is not disabled;
`strict-v1` and `auto` are. `--recalculate=off` is the mode of every sandboxed run, and a sandbox that refused it would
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

`tests/Rendlio.Cli.Tests/SandboxOptionsCliFixtureTests.cs` — the same contract through the real
binary, spawned with `RENDLIO_SANDBOX=1` in its environment. §16 reads the flag once at process
start, so a sandboxed run is a property of a process and not of an argument: the rows above hand
the policy in, and these ones are the only place the variable an operator actually sets is shown
to reach one.

- `The_option_is_refused_with_W8112_at_exit_3` — the three flag spellings §16 denies
  (`--fonts-dir`, `--use-system-fonts`, `--recalculate strict-v1`): W8112 at exit 3 each, the
  FS-12 §14 message naming the option as §16 spells it, and an empty output directory.
- `Each_refused_option_is_reported_on_its_own` — all three in one command line produce three
  W8112 lines; `A_repeated_fonts_dir_is_one_refused_option_rather_than_two_identical_lines` is the
  other side of the same rule, because §2's repeatable row is one option asked for twice.
- `Strict_v1_is_refused_by_the_sandbox_and_not_by_the_milestone` — the ordering inside
  `convert`. Both refusals are exit 3, so only the message says which fired, and a sandboxed host
  told FS-11 §3.8's "not available in this build" would conclude the option arrives at M4.
- `A_plain_sandboxed_convert_is_the_run_an_unsandboxed_one_would_have_been` and
  `Recalculate_off_under_the_sandbox_is_the_run_an_unsandboxed_one_would_have_been` — the
  controls, compared against the same invocation without the variable rather than against a
  remembered outcome.
- `The_same_font_options_are_ordinary_options_outside_sandbox_mode`,
  `Nothing_but_the_refusal_reaches_standard_output`.

The environment halves of the same two capabilities — `RENDLIO_FONTS_DIR` and
`RENDLIO_RECALCULATE` — stay asserted at engine level only. FS-10 §7's environment
precedence has not landed, so nothing in the CLI reads them yet and a row there would be asserting
a refusal for a value nothing resolves.

## Open decisions this fixture feeds

FS-12 **OPEN-8** — whether an explicitly passed `--use-system-fonts` under the sandbox is a
W8112 usage error (what ships) or a silently ignored no-op. When it is settled, this fixture
gains or loses a fifth asserted row.

## The option surface, now that it exists

Landed with RE-669 and, as this section expected, **unchanged**: FS-10's parser resolves the
options, `SandboxPolicy` refuses them, and the CLI only surfaces the refusal. The engine-level rows
were kept rather than moved — they are the only ones that can reach the two `RENDLIO_*`
spellings, and a modelled run is the one place `GuardFault` itself is observable — and the
`rendlio sheets convert` rows were added beside them, including the FS-12 §10 assertion that no
output file and no `.rendlio-partial` remains.

What is still owed: the environment halves at CLI level, with FS-10 §7's precedence front.
