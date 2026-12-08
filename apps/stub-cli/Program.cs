// rendlio-stub — contract-exact stand-in for the Rendlio CLI while M1 builds the real engine.
// Scope: exactly the FS-10 surface the FS-16 converter-worker uses (`sheets convert` /
// `sheets diagnose` / `sheets version` under the FS-10 §1 product-segment grammar,
// the FS-10 §4 exit-code table, a report.json that validates against
// schemas/compat-report.v1.schema.json; a clean convert reports no warnings and exits 0). Swap day: the real CLI replaces this binary in the
// worker image; the conformance suite (apps/cli-conformance) must pass against BOTH.
// Never add behaviour here that FS-10 does not define — contract gaps are spine RFCs, not edits.
//
// Stub-only test hooks (documented in CONFORMANCE.md; the real CLI has none of these — hooks
// live in the PLAY_* family the apps lane owns, never RENDLIO_*, which is the engine's family
// per FS-00 §2):
//   PLAY_STUB_EXIT=0|2|4|5    force an exit-path simulation after input validation
//   PLAY_STUB_SLEEP_MS=<n>    simulate slow work so --timeout genuinely fires
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;

const string stubVersion = "0.0.1-stub";
const string stubReleaseDate = "2026-10-07";
// FS-10 §1: `rendlio sheets <command>`, and the segment is required in the documented grammar —
// "one grammar everywhere", which is also why the container ENTRYPOINT is the bare binary.
const string productSegment = "sheets";
// How many pages the stub's placeholder document has. A constant rather than a property of the
// workbook — the stub does not paginate — and it is named because FS-10 OPEN-10's refusal below
// has to tell the user what the selection overran.
const int documentPages = 3;
var sw = Stopwatch.StartNew();
bool sandbox = Environment.GetEnvironmentVariable("RENDLIO_SANDBOX") == "1";
string? forced = Environment.GetEnvironmentVariable("PLAY_STUB_EXIT");
int sleepMs = int.TryParse(Environment.GetEnvironmentVariable("PLAY_STUB_SLEEP_MS"), out int sl) ? sl : 0;

int Usage(string? msg = null)
{
    if (msg is not null)
    {
        Console.Error.WriteLine($"rendlio: {msg}");
    }

    Console.Error.WriteLine($"usage: rendlio {productSegment} <convert|diagnose|version> <input> [-o <output>] [options]  (stub build)");
    Console.Error.WriteLine("       rendlio --version");
    return 3;
}
if (args.Length == 0)
{
    return Usage();
}

string versionLine = $"rendlio {stubVersion} ({stubReleaseDate}, stub) irVersion 1.0 reportSchemaVersion 1.0";

// FS-10 §1 leaves exactly two forms at the top level: the product segment, and `--version`.
// Anything else is a usage error — the pre-A2 bare verb (`rendlio convert …`) included, which is
// the whole point of reserving the segment now rather than at swap day.
if (args[0] == "--version")
{
    Console.Error.WriteLine(versionLine);
    return 0;
}
if (args[0] != productSegment)
{
    return Usage($"unknown command '{args[0]}': the grammar is 'rendlio {productSegment} <command>'");
}
if (args.Length == 1)
{
    return Usage("missing <command>");
}

string command = args[1];
if (command == "version")
{
    Console.Error.WriteLine(versionLine);
    return 0;
}
if (command is not ("convert" or "diagnose"))
{
    return Usage($"unknown command '{command}'");
}

if (sandbox)
{
    Console.Error.WriteLine("rendlio: RENDLIO_SANDBOX=1 acknowledged (stub no-op; real engine applies FS-12 §16)");
}

// ---- argument grammar (FS-10 §2; grammar accepted in full, semantics only where the worker needs them)
var flagOpts = new HashSet<string> { "--deterministic", "--use-system-fonts", "--quiet", "--verbose", "--log-json" };
var valOpts = new HashSet<string> { "-o", "--output", "--format", "--pages", "--sheets", "--dpi", "--png-pattern",
    "--culture", "--fonts-dir", "--recalculate", "--reference-date", "--timeout", "--max-memory", "--report",
    "--emit-ir", "--license" };
string? input = null;
var opt = new Dictionary<string, string>();
var seen = new HashSet<string>();
for (int i = 2; i < args.Length; i++) // 0 is the product segment, 1 the command
{
    string a = args[i];
    if (flagOpts.Contains(a))
    {
        seen.Add(a);
    }
    else if (valOpts.Contains(a))
    {
        if (i + 1 >= args.Length)
        {
            return Usage($"option '{a}' requires a value");
        }

        opt[a == "-o" ? "--output" : a] = args[++i];
    }
    else if (input is null && (a == "-" || !a.StartsWith('-')))
    {
        input = a;
    }
    else
    {
        return Usage($"unknown option '{a}'");
    }
}
if (input is null)
{
    return Usage("missing <input>");
}

string format = opt.GetValueOrDefault("--format", "pdf");
if (format is not ("pdf" or "pdfa" or "png"))
{
    return Usage($"invalid --format '{format}' (pdf|pdfa|png)");
}

if (!int.TryParse(opt.GetValueOrDefault("--timeout", sandbox ? "60" : "300"), out int timeoutS) || timeoutS <= 0)
{
    return Usage("invalid --timeout");
}

if (!int.TryParse(opt.GetValueOrDefault("--max-memory", "0"), out int maxMemMb) || maxMemMb < 0)
{
    return Usage("invalid --max-memory");
}

if (!int.TryParse(opt.GetValueOrDefault("--dpi", "150"), out int dpi) || dpi is < 96 or > 600)
{
    return Usage("invalid --dpi (96..600)");
}

bool deterministic = seen.Contains("--deterministic");
string? reportPath = opt.GetValueOrDefault("--report");
string? output = opt.GetValueOrDefault("--output");
if (command == "convert" && output is null)
{
    return Usage("convert requires -o <output>");
}

if (command == "diagnose" && output is not null)
{
    return Usage("diagnose never writes documents (FS-10 §3)");
}

if (opt.GetValueOrDefault("--recalculate") == "strict-v1")
{
    return Usage("--recalculate strict-v1 is not available in this build");
}

if (sandbox && opt.ContainsKey("--fonts-dir"))
{
    return Usage("Option '--fonts-dir' is disabled in sandbox mode (W8112)");
}

if (sandbox && seen.Contains("--use-system-fonts"))
{
    return Usage("Option '--use-system-fonts' is disabled in sandbox mode (W8112)"); // FS-12 §16: bundled fonts only under RENDLIO_SANDBOX=1
}

if (opt.ContainsKey("--license"))
{
    Console.Error.WriteLine("rendlio: stub ignores --license and stays in evaluation watermark mode");
}

var features = new List<Dictionary<string, object>>();
var warnings = new List<Dictionary<string, object>>();

// ---- input bytes + magic checks (FS-16 §3.1 step 7 mirrors these; FS-01 W1001/W1002 territory)
byte[] bytes;
if (input == "-")
{
    using var ms = new MemoryStream();
    using Stream stdin = Console.OpenStandardInput();
    stdin.CopyTo(ms);
    bytes = ms.ToArray();
}
else if (!File.Exists(input))
{
    return Usage($"input file not found: {input}");
}
else
{
    bytes = File.ReadAllBytes(input);
}

if (sleepMs > 0)
{
    Thread.Sleep(sleepMs); // simulated work, so --timeout can genuinely fire
}

string inputSha = Convert.ToHexStringLower(SHA256.HashData(bytes));
// input.fileName is deliberately NEVER emitted: FS-16 §3.1 step 10 — "the report's optional
// input.fileName stays absent (privacy)". The field is schema-optional; conformance asserts absence.
var sheets = new List<string>();
bool hasVba = false;
static bool Magic(byte[] b, params int[] m)
{
    if (b.Length < m.Length)
    {
        return false;
    }

    for (int i = 0; i < m.Length; i++)
    {
        if (b[i] != m[i])
        {
            return false;
        }
    }

    return true;
}
if (Magic(bytes, 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1))
{
    return Invalid("input is an encrypted or legacy CFB container — remove the password and retry");
}

if (!Magic(bytes, 0x50, 0x4B, 0x03, 0x04))
{
    return Invalid("input is not a ZIP container — not a valid .xlsx/.xlsm file");
}

try
{
    using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
    ZipArchiveEntry? wb = zip.GetEntry("xl/workbook.xml");
    if (wb is null)
    {
        return Invalid("ZIP container has no xl/workbook.xml — not an xlsx/xlsm workbook");
    }

    hasVba = zip.GetEntry("xl/vbaProject.bin") is not null;
    using var xr = XmlReader.Create(wb.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
    while (xr.Read())
    {
        if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "sheet")
        {
            sheets.Add(xr.GetAttribute("name") ?? $"Sheet{sheets.Count + 1}");
        }
    }
}
catch (Exception e) when (e is InvalidDataException or XmlException)
{
    return Invalid($"workbook container is corrupt: {e.Message}");
}
if (sheets.Count == 0)
{
    return Invalid("workbook declares no sheets");
}

// FS-10 §2: the names are matched against the workbook that was READ, so this sits below the
// container walk and its outcome is Invalid rather than Usage — an input refusal (report written,
// status invalid-input), not the report-less pre-flight class of CONFORMANCE.md row T13. The stub
// refused it as a usage error until RE-1040, which is a spelling the real binary cannot have: a
// CLI that has not opened the package does not know the sheet names to check the flag against.
if (opt.TryGetValue("--sheets", out string? sheetFilter))
{
    foreach (string name in sheetFilter.Split(','))
    {
        if (!sheets.Contains(name))
        {
            return Invalid($"unknown sheet '{name}' (--sheets matches exactly, case-sensitive)");
        }
    }
}

// ---- outcome resolution (FS-09 §4 ladder; forced hooks behave like mid-conversion engine outcomes)
if (forced == "5")
{
    Console.Error.WriteLine("rendlio: internal error (simulated by PLAY_STUB_EXIT=5). Please file an issue with the --verbose log.");
    return 5;
}
if (forced == "4")
{
    Console.Error.WriteLine("rendlio: memory cap exceeded (simulated by PLAY_STUB_EXIT=4)");
    // W8110 message is the FS-12 §14 normative byte template: "Memory use exceeded the {max}-byte cap".
    warnings.Add(Warn("W8110", "error", $"Memory use exceeded the {(long)(maxMemMb > 0 ? maxMemMb : 1024) * 1048576}-byte cap"));
    return Finish("resource-limit", 4);
}
if (sw.Elapsed.TotalSeconds > timeoutS)
{
    warnings.Add(Warn("W8109", "error", $"Conversion exceeded the {timeoutS}-second timeout"));
    return Finish("resource-limit", 4);
}
if (forced == "2")
{
    features.Add(Feature("F-CHT-bar", "unsupported", 1, "forced by PLAY_STUB_EXIT=2 (stub conformance hook)"));
}

if (hasVba) // FS-16 §13 play-xlsm-with-vba expects unsupported/exit 2 — see CONFORMANCE.md open row vs FS-09 §3
{
    features.Add(Feature("F-PARSE-macros", "unsupported", 1, "VBA project present; macros are never executed or rendered"));
}

if (command == "diagnose")
{
    features.Add(Feature("F-PARSE-workbook", "rendered", 1, null));
    features.Add(Feature("F-PARSE-worksheet", "rendered", sheets.Count, null));
}
else if (forced != "0") // PLAY_STUB_EXIT=0 simulates a licensed clean run (exit 0 needs zero warnings)
{
    warnings.Add(Warn("W9001", "warn", "No licence found — evaluation watermark applied."));
}

bool anyUnsupported = features.Any(f => (string)f["status"] == "unsupported");
string status = anyUnsupported ? "unsupported-content" : warnings.Count > 0 ? "warnings" : "success";
int exit = anyUnsupported ? 2 : warnings.Count > 0 ? 1 : 0;
return Finish(status, exit);

// ---- helpers -------------------------------------------------------------------------------
int Invalid(string msg)
{
    Console.Error.WriteLine($"rendlio: {msg}");
    return Finish("invalid-input", 3);
}
int Finish(string status, int exitCode)
{
    string mode = command;
    int pageCount = 0;
    if (mode == "convert" && exitCode <= 2)
    {
        string pageSpec = opt.GetValueOrDefault("--pages", "all");
        List<int>? selected = ParsePages(pageSpec, documentPages, out int pastEnd);
        if (selected is null)
        {
            return Usage($"invalid --pages '{pageSpec}'");
        }

        // FS-10 OPEN-10's shipped fallback, mirrored so that the two binaries refuse the same
        // command: a selection naming a page the document has not got is invalid INPUT (it is
        // decided against the document that was read, not from the command line), exit 3, nothing
        // written, and the page named is the SMALLEST one past the end. CONFORMANCE.md row T16.
        if (pastEnd > 0)
        {
            return Invalid(
                $"--pages '{pageSpec}' selects page {pastEnd}, and this workbook paginates to "
                + $"{documentPages} pages" + Environment.NewLine
                + "  Select pages this document has, or write 'all'.");
        }

        pageCount = selected.Count;
        if (format == "png")
        {
            string pattern = opt.GetValueOrDefault("--png-pattern", "{stem}-{page}.png");
            string stem = input == "-" ? "out" : Path.GetFileNameWithoutExtension(input);
            Directory.CreateDirectory(output!);
            byte[] png = Convert.FromBase64String( // 1x1 valid PNG, fixed bytes (deterministic)
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
            foreach (int p in selected)
            {
                File.WriteAllBytes(Path.Combine(output!, pattern.Replace("{stem}", stem)
                    .Replace("{page}", p.ToString()).Replace("{pages}", selected.Count.ToString())), png);
            }
        }
        else
        {
            byte[] pdf = BuildPdf(pageCount, format == "pdfa");
            if (output == "-") { using Stream so = Console.OpenStandardOutput(); so.Write(pdf, 0, pdf.Length); }
            else
            {
                File.WriteAllBytes(output!, pdf);
            }
        }
    }
    if (reportPath is not null)
    {
        var inputObj = new Dictionary<string, object> { ["sha256"] = inputSha, ["sizeBytes"] = bytes.Length };
        long total = (long)sw.Elapsed.TotalMilliseconds;
        var report = new Dictionary<string, object>
        {
            ["schemaVersion"] = "1.0",
            ["engine"] = new { name = "Rendlio Sheets", version = stubVersion, releaseDate = stubReleaseDate },
            ["input"] = inputObj,
            // `object?` because FS-10 §7.1 gives `maxMemoryBytes` a null for "no cap in force", as it
            // does for three other rows the real binary echoes; nothing else in the report is nullable.
            ["options"] = new Dictionary<string, object?> // free-form echo of effective values (FS-10 §7)
            {
                ["format"] = format,
                ["pages"] = opt.GetValueOrDefault("--pages", "all"),
                ["culture"] = opt.GetValueOrDefault("--culture", "en-US"),
                ["deterministic"] = deterministic,
                // FS-10 §7.1's own key and value shape for these two rows: `timeoutSeconds` in
                // seconds, `maxMemoryBytes` in BYTES (that table says why — RENDLIO_MAX_MEMORY is a
                // byte count and megabytes cannot carry it without rounding), and null when no cap
                // is in force. FS-09 §2 makes `options` "an exact echo of FS-10 flag values", so the
                // spelling is the contract and not this file's.
                ["timeoutSeconds"] = timeoutS,
                ["maxMemoryBytes"] = maxMemMb > 0 ? (long)maxMemMb * 1048576 : null,
                ["recalculate"] = "off",
                ["sandbox"] = sandbox,
                ["stub"] = true,
            },
            ["mode"] = mode,
            ["result"] = new { status, exitCode },
            ["pages"] = new { count = pageCount },
            ["sheets"] = sheets.Select((n, i) => new { name = n, index = i, printed = true }).ToArray(),
            ["features"] = features,
            ["fonts"] = new { substitutions = Array.Empty<object>(), missing = Array.Empty<string>() },
            ["formulas"] = new { cellsTotal = 0, cachedMissing = 0, recalcMode = "off" },
            ["warnings"] = warnings,
            ["timings"] = new { parseMs = Math.Min(1, total), layoutMs = 0, renderMs = 0, totalMs = total },
        };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (reportPath == "-")
        {
            Console.Error.WriteLine(json);
        }
        else
        {
            File.WriteAllText(reportPath, json, new UTF8Encoding(false));
        }
    }
    if (!seen.Contains("--quiet"))
    {
        Console.Error.WriteLine($"Rendlio Sheets {stubVersion} (stub) → {(command == "diagnose" ? "diagnose" : output)} " +
            $"({pageCount} pages, {(long)sw.Elapsed.TotalMilliseconds} ms) · {status} · exit {exitCode}");
    }

    return exitCode;
}
static Dictionary<string, object> Feature(string id, string st, int count, string? detail)
{
    var f = new Dictionary<string, object> { ["id"] = id, ["status"] = st, ["count"] = count };
    if (detail is not null)
    {
        f["detail"] = detail;
    }

    return f;
}
static Dictionary<string, object> Warn(string code, string severity, string message) =>
    new() { ["code"] = code, ["severity"] = severity, ["message"] = message };
// `pastEnd` is the smallest page the selection names that the document has not got, or 0 when it
// names none — FS-10 OPEN-10's own rule, so `--pages 1-1000` on a three-page document reports 4.
// The pages themselves still come back intersected, so a caller that does not refuse is unchanged.
static List<int>? ParsePages(string spec, int docPages, out int pastEnd)
{
    pastEnd = 0;
    if (spec == "all")
    {
        return Enumerable.Range(1, docPages).ToList();
    }

    var pages = new SortedSet<int>();
    foreach (string token in spec.Split(','))
    {
        string[] parts = token.Split('-');
        if (parts.Length == 1 && int.TryParse(parts[0], out int p) && p >= 1)
        {
            if (p <= docPages)
            {
                pages.Add(p);
            }
            else if (pastEnd == 0 || p < pastEnd)
            {
                pastEnd = p;
            }
        }
        else if (parts.Length == 2 && int.TryParse(parts[0], out int a) && int.TryParse(parts[1], out int b) && a >= 1 && b >= a)
        {
            for (int p2 = a; p2 <= Math.Min(b, docPages); p2++)
            {
                pages.Add(p2);
            }
            int first = Math.Max(a, docPages + 1);
            if (b > docPages && (pastEnd == 0 || first < pastEnd))
            {
                pastEnd = first;
            }
        }
        else
        {
            return null;
        }
    }
    return pages.ToList();
}
static byte[] BuildPdf(int pageCount, bool pdfa)
{
    // Minimal syntactically valid PDF with a fixed stub banner per page. Fixed
    // producer/no dates -> deterministic bytes. (PDF/A metadata is NOT emitted: stub output is a
    // placeholder document, honest to the byte about being one — see CONFORMANCE.md scope note.)
    var objs = new List<string>();
    string kids = string.Join(" ", Enumerable.Range(0, pageCount).Select(i => $"{3 + i} 0 R"));
    objs.Add("<< /Type /Catalog /Pages 2 0 R >>");
    objs.Add($"<< /Type /Pages /Kids [{kids}] /Count {pageCount} >>");
    int contentId = 3 + pageCount;
    for (int i = 0; i < pageCount; i++)
    {
        objs.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {contentId} 0 R " +
                 $"/Resources << /Font << /F1 {contentId + 1} 0 R >> >> >>");
    }

    string text = $"BT /F1 18 Tf 72 780 Td (RENDLIO EVALUATION{(pdfa ? " PDF/A-REQUESTED" : "")} - STUB OUTPUT) Tj ET";
    objs.Add($"<< /Length {text.Length} >>\nstream\n{text}\nendstream");
    objs.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
    var sb = new StringBuilder("%PDF-1.7\n");
    var offsets = new List<int>();
    for (int i = 0; i < objs.Count; i++)
    {
        offsets.Add(sb.Length);
        sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n");
    }
    int xref = sb.Length;
    sb.Append($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n");
    foreach (int off in offsets)
    {
        sb.Append($"{off:D10} 00000 n \n");
    }

    sb.Append($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    return Encoding.ASCII.GetBytes(sb.ToString());
}
