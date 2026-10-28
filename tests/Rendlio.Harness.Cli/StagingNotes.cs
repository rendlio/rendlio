using System.Globalization;

namespace Rendlio.Harness.Cli;

/// <summary>One file's block of the staging tree's <c>NOTES.md</c>.</summary>
/// <param name="File">The staged file, relative to the staging root and forward-slashed.</param>
/// <param name="Origin">Where it came from and who owns it — the sidecar's <c>source.origin</c>.</param>
/// <param name="PermissionRef">
/// The permission record under <c>legal/permissions/</c>, repo-relative. This is the evidence FS-13
/// §1.5 step 1 requires; the operator writes the record, the sweep only checks that it is there.
/// </param>
/// <param name="Publishable">
/// Whether the operator may publish the file. <see langword="true"/> makes it a corpus-public
/// candidate; <see langword="false"/> makes it a confidential hold (§1.6).
/// </param>
/// <param name="Locale">BCP-47, which becomes the sidecar's <c>locale</c> and the render's culture.</param>
/// <param name="Visual">
/// What matters visually about the file, in the operator's words. Human context for the feature
/// tagging that follows; the sweep records it and never interprets it.
/// </param>
internal sealed record StagingNote(
    string File,
    string Origin,
    string PermissionRef,
    bool Publishable,
    string Locale,
    string? Visual);

/// <summary>
/// Reads the operator staging tree's <c>NOTES.md</c> — the triage the amendment of
/// 2026-10-07 puts beside the files.
/// </summary>
/// <remarks>
/// <para><strong>The grammar is FS-13 <c>OPEN-14</c>, and this is its documented fallback.</strong>
/// The amendment states what NOTES.md says about each file — origin and ownership, publishable
/// yes|no, locale, what matters visually — and not how it says it. The staging folder does not exist
/// yet (verified 2026-10-20), so there is no operator spelling to read; inventing one silently would
/// be the guess this repo does not make. The shape below is deliberately the plainest thing that
/// carries those four facts, it is documented in <c>docs/CORPUS-INTAKE.md</c>, and the OPEN row
/// records that the first real NOTES.md decides whether the reader moves to meet it.</para>
/// <para><strong>A block per file, one fact per line:</strong></para>
/// <code>
/// ## quarterly-invoice-fr.xlsx
/// origin: ACME SA sample pack, operator's own copy
/// permissionRef: legal/permissions/2026-10-operator-self.md
/// publishable: yes
/// locale: fr-FR
/// visual: three sheets, fr-FR grouping with NBSP, data bars on column G
/// </code>
/// <para>Anything before the first <c>##</c> is preamble and is ignored, so the file can open with
/// prose. Inside a block every non-blank line is <c>key: value</c>; a wrapped sentence is a finding
/// rather than a continuation, because a reader that guessed at continuations would silently swallow
/// a mistyped key.</para>
/// <para><strong>The shape is closed, like the sidecars'.</strong> An undeclared key is a finding.
/// Each of the five changes what the sweep concludes — <c>publishable</c> decides the tier,
/// <c>permissionRef</c> decides whether there is any intake at all — so a block carrying
/// <c>publishible: yes</c> is a file that quietly became a hold.</para>
/// <para><strong>File names are matched ordinally.</strong> Windows would match a differently-cased
/// name and Linux would not, and one staging tree has to get one verdict on both
/// (<c>docs/DEVELOPMENT.md</c> §6 checklist row 2). A note whose heading does not name a staged
/// file is a finding, which is what makes a rename visible rather than silently un-noting a file.
/// </para>
/// </remarks>
internal static class StagingNotes
{
    /// <summary>The triage file's name inside the staging root.</summary>
    internal const string FileName = "NOTES.md";

    /// <summary>The keys a block declares, in the order the documentation writes them.</summary>
    internal static readonly string[] Keys = ["origin", "permissionRef", "publishable", "locale", "visual"];

    /// <summary>The outcome of one read.</summary>
    /// <param name="Notes">One note per block, in file order, or null when the file did not read.</param>
    /// <param name="Findings">One line per problem, each naming the line it is on.</param>
    internal sealed record Result(IReadOnlyList<StagingNote>? Notes, IReadOnlyList<string> Findings);

    /// <summary>Reads the triage file from a staging root.</summary>
    /// <param name="stagingRoot">Absolute path of the staging directory.</param>
    /// <returns>The notes, or the reasons there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stagingRoot"/> is null.</exception>
    internal static Result Load(string stagingRoot)
    {
        ArgumentNullException.ThrowIfNull(stagingRoot);

        string path = Path.Combine(stagingRoot, FileName);
        if (!File.Exists(path))
        {
            return new Result(
                null,
                [FileName + " is missing from the staging tree, so nothing there has been triaged"]);
        }

        try
        {
            return Read(File.ReadAllText(path));
        }
        catch (IOException ex)
        {
            return new Result(null, [FileName + " cannot be read — " + ex.Message]);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new Result(null, [FileName + " cannot be read — " + ex.Message]);
        }
    }

    /// <summary>Reads the triage file from its text. Exposed so the tests can drive it directly.</summary>
    /// <param name="markdown">The file's text.</param>
    /// <returns>The notes, or the reasons there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is null.</exception>
    internal static Result Read(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var findings = new List<string>();
        var notes = new List<StagingNote>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        string? file = null;
        int heading = 0;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            int number = index + 1;

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Close(file, heading, values, seen, notes, findings);

                file = line[3..].Trim();
                heading = number;
                values.Clear();

                if (file.Length == 0)
                {
                    findings.Add(At(number) + "a '##' heading names no file");
                }

                continue;
            }

            if (line.Length == 0 || file is null)
            {
                // Blank, or preamble ahead of the first heading. Prose before the first block is how
                // an operator would open the file, and refusing it would be a rule about writing
                // rather than about triage.
                continue;
            }

            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                findings.Add(
                    At(number) + "'" + line + "' is not 'key: value'. Inside a block every line is one"
                        + " fact; a wrapped sentence is a mistyped key nobody would notice.");
                continue;
            }

            string key = line[..colon].Trim();
            string value = line[(colon + 1)..].Trim();

            if (!Keys.Contains(key, StringComparer.Ordinal))
            {
                findings.Add(
                    At(number) + "'" + key + "' is not one of " + string.Join(", ", Keys));
                continue;
            }

            if (!values.TryAdd(key, value))
            {
                findings.Add(At(number) + "'" + key + "' is given twice for " + file);
            }
        }

        Close(file, heading, values, seen, notes, findings);

        if (notes.Count == 0 && findings.Count == 0)
        {
            findings.Add(FileName + " holds no '## <file>' block, so nothing there has been triaged");
        }

        return findings.Count > 0 ? new Result(null, findings) : new Result(notes, []);
    }

    private static void Close(
        string? file,
        int heading,
        Dictionary<string, string> values,
        HashSet<string> seen,
        List<StagingNote> notes,
        List<string> findings)
    {
        if (file is null || file.Length == 0)
        {
            return;
        }

        if (!seen.Add(file))
        {
            findings.Add(At(heading) + "'" + file + "' has a second block");
            return;
        }

        bool sound = true;
        foreach (string required in Keys.Where(key => !string.Equals(key, "visual", StringComparison.Ordinal)))
        {
            if (!values.TryGetValue(required, out string? given) || given.Length == 0)
            {
                findings.Add(At(heading) + "'" + file + "' declares no '" + required + "'");
                sound = false;
            }
        }

        if (!sound)
        {
            return;
        }

        string publishable = values["publishable"];
        if (!string.Equals(publishable, "yes", StringComparison.Ordinal)
            && !string.Equals(publishable, "no", StringComparison.Ordinal))
        {
            // Ordinal and exactly these two words: "true", "y" and "Yes" would all have to be read as
            // one of them, and the one that decides the tier is not a field to be generous about.
            findings.Add(
                At(heading) + "'" + file + "' declares publishable '" + publishable + "', not yes or no");
            return;
        }

        notes.Add(new StagingNote(
            file,
            values["origin"],
            values["permissionRef"],
            string.Equals(publishable, "yes", StringComparison.Ordinal),
            values["locale"],
            values.TryGetValue("visual", out string? visual) && visual.Length > 0 ? visual : null));
    }

    private static string At(int line) =>
        FileName + " line " + line.ToString(CultureInfo.InvariantCulture) + ": ";
}
