using System.Reflection;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// ADR-001's containment rule, as a test: "no PdfSharp type may leak outside
/// <c>src/Rendlio.Render.Pdf</c>".
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it needs one.</b> <c>spec/dependency-policy.json</c>'s row for PDFsharp says so itself —
/// "ADR-001 also confines PdfSharp *types* to <c>src/Rendlio.Render.Pdf</c>; that is a
/// type-visibility rule this gate cannot see, so it stays a review rule." A review rule survives
/// exactly as long as the reviewer who remembers it. This is the executable half.
/// </para>
/// <para>
/// <b>What "leak" means here, and why the surface is the right place to check.</b> A PdfSharp type
/// in a <see langword="public"/> signature of this assembly would make PdfSharp part of the contract
/// every consumer compiles against, which is what ADR-001's swap criteria are supposed to keep
/// escapable at M4 — the whole point of <c>IPdfEmitter</c> is that a second implementation is
/// writable and the first one is replaceable. An <see langword="internal"/> use is the
/// implementation, which is where ADR-001 puts it.
/// </para>
/// <para>
/// <b>The reference itself is checked too</b>, from the other direction: no other project in the
/// repository may take the package. That half is <c>tools/licence-gate</c>'s
/// <c>PdfSharpContainmentTests</c> and the <c>projects-only</c> restriction on the six
/// <c>Microsoft.Extensions.*</c> policy rows (ADR-001 Addendum A §A.7's closing note), so it is not
/// duplicated here — what is here is the part a policy file cannot express.
/// </para>
/// </remarks>
public class Fs07PdfSharpContainmentTests
{
    /// <summary>The assembly-name prefix every PdfSharp assembly shares.</summary>
    private const string PdfSharpPrefix = "PdfSharp";

    [Fact]
    public void No_PdfSharp_type_appears_in_this_assemblys_public_surface()
    {
        List<string> leaks = [];

        foreach (Type type in typeof(PdfSharpEmitter).Assembly.GetExportedTypes())
        {
            foreach (Type named in Surface(type))
            {
                if (IsPdfSharp(named))
                {
                    leaks.Add($"{type.FullName} exposes {named.FullName}");
                }
            }
        }

        Assert.True(
            leaks.Count == 0,
            "ADR-001 confines PdfSharp types to src/Rendlio.Render.Pdf, and these public members "
            + "would put one in the contract a consumer compiles against:\n"
            + string.Join("\n", leaks));
    }

    [Fact]
    public void The_emitter_is_the_only_type_in_the_assembly_that_names_PdfSharp_at_all()
    {
        // Containment inside the assembly as well as at its edge. Nothing forces it — an internal
        // helper naming a PdfDictionary would break no rule ADR-001 states — but ADR-001's swap
        // criteria are priced on the assumption that the dependency sits in one place, and a helper
        // that grew a PdfSharp parameter is how a one-file swap becomes a five-file one. PdfBytes is
        // the shape that keeps it true: it reads the SAVED BYTES rather than the object model, which
        // is also §A.6 instruction 8.
        //
        // Read as CODE. The other files of the project mention PdfSharp in their remarks dozens of
        // times, and this row used to hold only for as long as none of those sentences ended in the
        // word — a period after "PdfSharp" in a comment was a containment failure with a bare
        // collection diff for a message. Comments are stripped before the scan, so what is left is
        // a using directive or a qualified name, which is what the rule is about.
        string[] sources =
        [
            .. Directory.EnumerateFiles(
                SpecFixtures.ResolveRepositoryPath("src/Rendlio.Render.Pdf"),
                "*.cs",
                SearchOption.AllDirectories),
        ];

        Assert.NotEmpty(sources);

        List<string> naming = [];
        foreach (string source in sources)
        {
            string code = CSharpComments.Strip(File.ReadAllText(source));
            if (code.Contains(PdfSharpPrefix + ".", StringComparison.OrdinalIgnoreCase))
            {
                naming.Add(Path.GetFileName(source));
            }
        }

        naming.Sort(StringComparer.Ordinal);

        // PdfSharpEmitter.cs names the namespaces in its usings and is the one file allowed to.
        Assert.True(
            naming.Count == 1 && naming[0] == "PdfSharpEmitter.cs",
            "ADR-001 confines PdfSharp to one file of src/Rendlio.Render.Pdf, PdfSharpEmitter.cs, and "
            + "these files name a PdfSharp namespace or type in code (comments stripped): ["
            + string.Join(", ", naming)
            + "]. A second file naming it is how the one-file swap ADR-001 prices becomes a several-file "
            + "one — read the saved bytes through PdfBytes instead (Addendum A §A.6 instruction 8). "
            + "An empty list means the emitter itself no longer names PdfSharp, which is a renamed or "
            + "moved emitter and this test's needle needs re-aiming.");
    }

    [Fact]
    public void The_emitter_enters_no_PdfSharp_drawing_type()
    {
        // ADR-001 Addendum A §A.6 instruction 1, which is the SINGLE condition swap criterion 3's
        // pass depends on: "no XFont, no XGraphics, no AddCharacters". §A.3's verdict — the subset
        // bytes arrive in the file unchanged, at the length we declared, under the tag we computed —
        // holds only because nothing in the emitter arrangement parses the font, and the moment
        // anything draws through PdfSharp that measurement is void.
        //
        // XUnit — the measurement type, unrelated to the test framework — is the one PdfSharp.Drawing
        // type the emitter does name, for the page box, and it enters no font machinery.
        string emitter = File.ReadAllText(
            SpecFixtures.ResolveRepositoryPath("src/Rendlio.Render.Pdf/PdfSharpEmitter.cs"));

        foreach (string banned in new[] { "XGraphics", "XFont", "AddCharacters", "XTextFormatter", "XPen", "XBrush" })
        {
            // The names appear in this file's own prose and in the emitter's remarks, so the check
            // is for a use rather than a mention: a use is followed by a dot, an opening bracket, or
            // whitespace and an identifier.
            Assert.False(
                System.Text.RegularExpressions.Regex.IsMatch(
                    emitter,
                    @"(?<![/*\w])" + banned + @"\s*[.(\[]",
                    System.Text.RegularExpressions.RegexOptions.None),
                banned + " is used in the emitter. ADR-001 Addendum A §A.6 instruction 1 forbids it, "
                + "and §A.3's criterion-3 pass is void the moment anything draws through PdfSharp.");
        }
    }

    /// <summary>Every type named by one exported type's public and protected surface.</summary>
    /// <param name="type">The exported type.</param>
    /// <returns>The types its signatures name.</returns>
    private static IEnumerable<Type> Surface(Type type)
    {
        const BindingFlags Flags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.DeclaredOnly;

        if (type.BaseType is not null)
        {
            yield return type.BaseType;
        }

        foreach (Type contract in type.GetInterfaces())
        {
            yield return contract;
        }

        foreach (MethodBase method in type.GetMethods(Flags).Cast<MethodBase>().Concat(type.GetConstructors(Flags)))
        {
            if (!method.IsPublic && !method.IsFamily && !method.IsFamilyOrAssembly)
            {
                continue;
            }

            if (method is MethodInfo info)
            {
                yield return info.ReturnType;
            }

            foreach (ParameterInfo parameter in method.GetParameters())
            {
                yield return parameter.ParameterType;
            }
        }

        foreach (PropertyInfo property in type.GetProperties(Flags))
        {
            // Accessibility has to be read off the accessors: GetProperties has no visibility
            // filter of its own, so a private property whose type is a PdfSharp one — the emitter
            // has three, which is how it holds the document — would otherwise read as a leak. The
            // rule is about the contract a consumer compiles against, and a private member is not
            // in it.
            if (property.GetAccessors(nonPublic: true).Any(
                accessor => accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly))
            {
                yield return property.PropertyType;
            }
        }

        foreach (FieldInfo field in type.GetFields(Flags))
        {
            if (field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly)
            {
                yield return field.FieldType;
            }
        }
    }

    /// <summary>Whether a type comes from a PdfSharp assembly, following generic arguments.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True when it, or anything it is built from, is PdfSharp's.</returns>
    private static bool IsPdfSharp(Type type)
    {
        if (type.Assembly.GetName().Name?.StartsWith(PdfSharpPrefix, StringComparison.Ordinal) == true)
        {
            return true;
        }

        if (type.HasElementType && type.GetElementType() is Type element)
        {
            return IsPdfSharp(element);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(IsPdfSharp);
    }
}
