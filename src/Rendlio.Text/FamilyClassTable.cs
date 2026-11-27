using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Rendlio.Text;

/// <summary>
/// The three classes FS-06 §1 step 5b sorts an unmapped family into, and the only three: a bundled
/// set that answers every request with one of a serif, a monospace and a sans face can express no
/// more, and a fourth class with no face to point at would be a name for a decision nothing acts on.
/// </summary>
public enum FontFamilyClass
{
    /// <summary>
    /// Proportional, unserifed. Step 5b's default, and the class every family with no other
    /// evidence takes.
    /// </summary>
    Sans,

    /// <summary>Proportional, serifed.</summary>
    Serif,

    /// <summary>Fixed-pitch, serifed or not — the class a table of figures is laid out in.</summary>
    Monospace,
}

/// <summary>
/// One row of FS-06 §1 step 5b's name table: the families whose class is stated by name, because no
/// face carrying them is available for the classification fields to be read off.
/// </summary>
/// <param name="RequestedFamilies">
/// The families this row answers, compared the way FS-06 §3's table compares — trimmed,
/// ordinal-case-insensitive, exact string, no prefix matching.
/// </param>
/// <param name="Class">The class those families belong to.</param>
public sealed record FamilyClassRow(ImmutableArray<string> RequestedFamilies, FontFamilyClass Class);

/// <summary>
/// FS-06 §1 step 5b's classification, in full: the stated name table, the target family each class
/// resolves to, and the reading of a face's own <c>OS/2</c> fields when one is available.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why step 5b exists.</b> Before FS-06 OPEN-1 was resolved, a family with no §3 row and no face
/// went straight to step 6 and came back as Carlito — the sans face — whatever it was. A workbook
/// set in Garamond therefore rendered in a sans, and the compat report said so honestly and could
/// say nothing better, because the bundled set held no serif to offer. It holds three now (FS-06
/// §2), so the honest answer improves: the fallback still <em>is</em> a fallback — W5003, reason
/// <c>fallback</c>, the family in <c>fonts.missing[]</c> — and it lands on a face of the right kind.
/// </para>
/// <para>
/// <b>The name table is stated, not inferred.</b> It is a published list compared exactly the way
/// FS-06 §3's table is, for the same reason §3 gives: a family this table sorts one way and Excel
/// sorts the other is an edit to the FS, not a pattern to widen in code. There is no prefix
/// matching and no token heuristic — "Courier New PS" is not "Courier New" here any more than
/// "Calibri Light" is "Calibri" there — so a name the table does not carry takes
/// <see cref="FontFamilyClass.Sans"/>, which is the class the overwhelming majority of workbook
/// families are and the one the chain already defaulted to.
/// </para>
/// <para>
/// <b>A face's own fields outrank the table</b> (<see cref="ClassOf(SfntFaceFlags)"/>). The only way
/// a family can be present and still reach step 5b is FS-06 §1's fsType gate: every face carrying
/// it was refused for embedding. Those faces were opened, matched and rejected by this conversion's
/// own sources, so reading two more fields off them puts no new input into the answer — and they
/// describe the very family the workbook named, which no table of names can do as well. Nothing
/// here reaches for a font the options declined to consult: FS-00 §3 R4 makes the output a function
/// of the input bytes and the options alone, and probing the platform's font set to classify a name
/// would make two boxes disagree about a workbook neither of them could render.
/// </para>
/// </remarks>
public sealed class FamilyClassTable : IFamilyClassTable
{
    /// <summary>FS-06 §2's serif metric substitute, and step 5b's serif target.</summary>
    private const string LiberationSerif = "Liberation Serif";

    /// <summary>FS-06 §2's monospace face, and step 5b's monospace target.</summary>
    private const string LiberationMono = "Liberation Mono";

    /// <summary>
    /// FS-06 §2's Calibri-metric sans face, step 5b's sans target and §1 step 6's last resort.
    /// </summary>
    /// <remarks>
    /// Carlito rather than Liberation Sans, although both are sans and the second is the Arial
    /// metric clone. The families that reach step 5b as sans are the ones no table named, and the
    /// workbook they sit in is overwhelmingly a Calibri-defaulted one (FS-03's Normal style), so
    /// Carlito keeps an unnamed sans on the same metrics as the rest of the sheet. It is also what
    /// step 6 ends at, which keeps the two ends of the chain one face rather than two.
    /// </remarks>
    private const string Carlito = "Carlito";

    /// <summary><c>OS/2.sFamilyClass</c> high byte 8 — Sans Serif.</summary>
    private const int FamilyClassSansSerif = 8;

    /// <summary><c>OS/2.sFamilyClass</c> high bytes 1–5 and 7 — the six serif classes.</summary>
    private static readonly ImmutableArray<int> SerifFamilyClasses = [1, 2, 3, 4, 5, 7];

    /// <summary><c>panose[0]</c> <c>bFamilyType</c> 2 — Latin Text.</summary>
    private const int PanoseLatinText = 2;

    /// <summary><c>panose[3]</c> <c>bProportion</c> 9 — Monospaced.</summary>
    private const int PanoseMonospaced = 9;

    /// <summary><c>panose[1]</c> <c>bSerifStyle</c> 2–10 — the nine serifed styles.</summary>
    private static readonly ImmutableArray<int> PanoseSerifStyles = [2, 3, 4, 5, 6, 7, 8, 9, 10];

    /// <summary><c>panose[1]</c> <c>bSerifStyle</c> 11–15 — the five unserifed styles.</summary>
    private static readonly ImmutableArray<int> PanoseSansStyles = [11, 12, 13, 14, 15];

    /// <summary>
    /// The name table, in the order FS-06 §1 step 5b prints it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ordered, and asserted to be, for the reason <see cref="MetricSubstitutionTable.Rows"/> is:
    /// the table is a published contract rather than a lookup's implementation detail, and an
    /// unordered set could not be diffed against the FS one line at a time.
    /// </para>
    /// <para>
    /// <b>What is deliberately absent.</b> Every family FS-06 §3 already has a row for — Arial,
    /// Times New Roman, Courier New, Segoe UI, Georgia, Calibri, Cambria, Aptos — is unreachable
    /// here, because step 4 answered first; listing them would be a second, quieter statement of a
    /// mapping §3 owns. And Tw Cen MT, which reads as a serif name and is not one (Twentieth
    /// Century is a geometric sans), is absent on purpose: it takes the default and resolves to
    /// Carlito, which is the right face for it.
    /// </para>
    /// </remarks>
    internal static ImmutableArray<FamilyClassRow> Rows { get; } =
    [
        new(["Garamond", "Book Antiqua", "Bookman Old Style", "Century Schoolbook"], FontFamilyClass.Serif),
        new(["Constantia", "Palatino Linotype", "Rockwell", "Cambria Math"], FontFamilyClass.Serif),
        new(["Courier", "Consolas", "Lucida Console"], FontFamilyClass.Monospace),
        new(["Lucida Sans Typewriter", "Cascadia Code", "Cascadia Mono"], FontFamilyClass.Monospace),
    ];

    /// <summary><see cref="Rows"/> flattened onto the one question <see cref="Classify"/> asks.</summary>
    private static readonly FrozenDictionary<string, FontFamilyClass> Lookup =
        Rows.SelectMany(static row => row.RequestedFamilies.Select(
                family => KeyValuePair.Create(family, row.Class)))
            .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private FamilyClassTable()
    {
    }

    /// <summary>
    /// The table. FS-06 §1 step 5b publishes one, so there is one — and it is the default of
    /// <see cref="FontResolverOptions.FamilyClasses"/>, because §1 lists 5b as a step of the
    /// pipeline rather than as an option a host may decline.
    /// </summary>
    public static FamilyClassTable Instance { get; } = new();

    /// <summary>
    /// FS-06 §1 step 5b's name table, in the order the FS prints it — a read-only view of
    /// <see cref="Rows"/> rather than a second copy, so the table a reader is shown and the table
    /// <see cref="Classify"/> answers from cannot disagree.
    /// </summary>
    public static IReadOnlyList<FamilyClassRow> Published => Rows;

    /// <summary>
    /// The bundled family FS-06 §1 step 5b resolves each class to.
    /// </summary>
    /// <param name="familyClass">The class.</param>
    /// <returns>
    /// A family name FS-06 §2 bundles, matched through the bundled set by the same family and style
    /// rules as any other request.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="familyClass"/> is not one of the three <see cref="FontFamilyClass"/> names.
    /// </exception>
    public static string TargetFamily(FontFamilyClass familyClass) => familyClass switch
    {
        FontFamilyClass.Serif => LiberationSerif,
        FontFamilyClass.Monospace => LiberationMono,
        FontFamilyClass.Sans => Carlito,
        _ => throw new ArgumentOutOfRangeException(nameof(familyClass), familyClass, null),
    };

    /// <summary>
    /// Sorts a requested family by name, or declines.
    /// </summary>
    /// <remarks>
    /// Trimmed before it is looked up, for the reason FS-06 §1's family matcher and §3's table
    /// trim: both match trimmed, so padding is not part of the family the workbook named, and a
    /// table that answered differently would put a hole in step 5b that the steps before it do not
    /// have.
    /// </remarks>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>
    /// The class, or <see langword="null"/> when the table has no row for the family — which FS-06
    /// §1 step 5b reads as <see cref="FontFamilyClass.Sans"/>, in the resolver rather than here, so
    /// that "this table said nothing" and "this table said sans" stay two different answers.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="requestedFamily"/> is <see langword="null"/>.
    /// </exception>
    public FontFamilyClass? Classify(string requestedFamily)
    {
        ArgumentNullException.ThrowIfNull(requestedFamily);
        return Lookup.TryGetValue(requestedFamily.Trim(), out FontFamilyClass row) ? row : null;
    }

    /// <summary>
    /// Sorts a face by its own <c>OS/2</c> classification fields, or declines.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The three signals are read in a stated order, and it is the order of how specific each is
    /// about the question being asked.
    /// </para>
    /// <list type="number">
    /// <item>
    /// <b><c>panose</c> proportion, for monospace only.</b> <c>sFamilyClass</c> cannot express
    /// fixed pitch at all — there is no monospace class in it — so the one field that can is asked
    /// first. Read only for <c>bFamilyType</c> 2 (Latin Text), because byte 3 means something else
    /// under every other family type.
    /// </item>
    /// <item>
    /// <b><c>sFamilyClass</c>.</b> Six of its classes are serif kinds and one is Sans Serif; the
    /// rest (Ornamentals, Scripts, Symbolic, the reserved values and "no classification") say
    /// nothing about serifs and are passed over rather than guessed at.
    /// </item>
    /// <item>
    /// <b><c>panose</c> serif style</b>, again for Latin Text only — the fallback for the many
    /// faces that leave <c>sFamilyClass</c> at 0 and fill <c>panose</c> in.
    /// </item>
    /// </list>
    /// </remarks>
    /// <param name="flags">The face's fields, as FS-06 §1's scan already read them.</param>
    /// <returns>The class, or <see langword="null"/> when the face classifies itself as none.</returns>
    internal static FontFamilyClass? ClassOf(SfntFaceFlags flags)
    {
        bool latinText = flags.PanoseFamilyType == PanoseLatinText;

        if (latinText && flags.PanoseProportion == PanoseMonospaced)
        {
            return FontFamilyClass.Monospace;
        }

        if (SerifFamilyClasses.Contains(flags.FamilyClass))
        {
            return FontFamilyClass.Serif;
        }

        if (flags.FamilyClass == FamilyClassSansSerif)
        {
            return FontFamilyClass.Sans;
        }

        if (latinText && PanoseSerifStyles.Contains(flags.PanoseSerifStyle))
        {
            return FontFamilyClass.Serif;
        }

        if (latinText && PanoseSansStyles.Contains(flags.PanoseSerifStyle))
        {
            return FontFamilyClass.Sans;
        }

        return null;
    }
}
