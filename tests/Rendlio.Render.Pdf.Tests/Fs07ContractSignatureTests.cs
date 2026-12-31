using System.Globalization;
using System.Reflection;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §1's declaration block, held to the compiled one signature by signature.
/// </summary>
/// <remarks>
/// <para>
/// <c>Fs07EmitterContractTests</c> holds the two halves together by <em>member name</em>, and holds
/// the parameter <em>types</em> against the code alone. That leaves the gap this file closes: §1's
/// block could go back to saying <c>string imageId</c>, or lose <c>cap</c> and <c>join</c>, or drop
/// the <c>?</c> that distinguishes a solid stroke from an empty dash, and every existing assertion
/// would still pass while the FS text — which is the requirement (FS-00 §12) — described a
/// different interface from the one that shipped. Each of those is one of the four changes this
/// front made to §1 on purpose, so each is exactly what has to stay written down.
/// </para>
/// <para>
/// The comparison is textual in one direction only: the expected string is rendered from
/// reflection, so it cannot drift from the assembly, and the FS side is parsed. A mismatch names
/// both spellings.
/// </para>
/// </remarks>
public class Fs07ContractSignatureTests
{
    /// <summary>The projects an emitter may never reach — FS-00 §3 R1, §4.</summary>
    private static readonly string[] ForbiddenAssemblies =
    [
        "Rendlio.Charts",
        "Rendlio.Cli",
        "Rendlio.Engine",
        "Rendlio.Layout",
        "Rendlio.Model",
        "Rendlio.Ooxml",
        "Rendlio.Recalc",
        "Rendlio.Text",
    ];

    /// <summary>The C# keyword for each primitive the contract spells, so the rendering matches §1's.</summary>
    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void",
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(double)] = "double",
        [typeof(int)] = "int",
        [typeof(string)] = "string",
        [typeof(uint)] = "uint",
        [typeof(ushort)] = "ushort",
    };

    [Fact]
    public void The_font_payload_carries_EmbedFonts_arguments_after_the_id_in_its_order()
    {
        // FS-06 §11.6 hands the emitter ten values and EmbedFont takes them in that order; the id
        // is the lookup key here, so PdfFontPayload is the other nine and must stay in step with
        // arguments two through ten. The Engine child copies them positionally.
        string[] payload =
        [
            .. Assert.Single(typeof(PdfFontPayload).GetConstructors())
                .GetParameters()
                .Select(static parameter => parameter.Name ?? string.Empty),
        ];

        string[] arguments =
        [
            .. typeof(IPdfEmitter)
                .GetMethod(nameof(IPdfEmitter.EmbedFont))!
                .GetParameters()
                .Skip(1)
                .Select(static parameter => parameter.Name ?? string.Empty),
        ];

        Assert.Equal(
            [
                "SubsetBytes", "SubsetTag", "UsedGids", "GidToUnicode", "GidToAdvance", "UnitsPerEm",
                "GlyphCount", "Synthetic", "Descriptor",
            ],
            payload);
        Assert.Equal(
            arguments,
            payload.Select(static name => char.ToLower(name[0], CultureInfo.InvariantCulture) + name[1..]));
    }

    [Fact]
    public void The_second_implementation_of_the_contract_reaches_nothing_above_stage_6()
    {
        // ADR-001's claim is that a PDF writer other than PdfSharp is writable against this seam.
        // The claim's only proof today is RecordingEmitter, and the proof is only worth something
        // if the assembly holding it does not itself reach for the layers an emitter must not see.
        // Fs07EmitterContractTests makes this assertion about src/; this makes it about the one
        // assembly that actually implements the interface.
        Assert.Contains(typeof(IPdfEmitter), typeof(RecordingEmitter).GetInterfaces());

        string[] referenced =
        [
            .. typeof(RecordingEmitter).Assembly
                .GetReferencedAssemblies()
                .Select(static reference => reference.Name ?? string.Empty),
        ];

        Assert.Contains("Rendlio.Ir", referenced);
        Assert.Contains("Rendlio.Render.Pdf", referenced);

        foreach (string forbidden in ForbiddenAssemblies)
        {
            Assert.DoesNotContain(forbidden, referenced);
        }
    }

    /// <summary>One member's declaration as §1 would have to spell it.</summary>
    /// <param name="method">The compiled member.</param>
    /// <returns>The normalised <c>returnType Name(parameters)</c>.</returns>
    private static string Spell(MethodInfo method) =>
        $"{Spell(method.ReturnType)} {method.Name}("
        + string.Join(", ", method.GetParameters().Select(Spell))
        + ")";

    /// <summary>One parameter as §1 would have to spell it, nullable annotation included.</summary>
    /// <param name="parameter">The compiled parameter.</param>
    /// <returns>The normalised <c>Type name</c>.</returns>
    private static string Spell(ParameterInfo parameter)
    {
        string type = Spell(parameter.ParameterType);

        if (!parameter.ParameterType.IsValueType
            && new NullabilityInfoContext().Create(parameter).WriteState == NullabilityState.Nullable)
        {
            type += "?";
        }

        return $"{type} {parameter.Name}";
    }

    /// <summary>A type in its C# source spelling, generic arguments and all.</summary>
    /// <param name="type">The type to spell.</param>
    /// <returns>The spelling.</returns>
    private static string Spell(Type type)
    {
        if (type.IsArray)
        {
            return Spell(type.GetElementType()!) + "[]";
        }

        if (Keywords.TryGetValue(type, out string? keyword))
        {
            return keyword;
        }

        if (!type.IsGenericType)
        {
            return type.Name;
        }

        string name = type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)];

        return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(Spell))}>";
    }
}
