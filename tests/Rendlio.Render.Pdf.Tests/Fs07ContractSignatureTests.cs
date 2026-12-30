using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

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
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const string ContractSection = "## 1. IPdfEmitter contract";

    private const string PayloadSource = "src/Rendlio.Render.Pdf/PdfFontPayload.cs";

    /// <summary>A spelled cardinal qualifying "member(s)" — how the payload's remarks state its arity.</summary>
    private const string MemberCardinal =
        @"\b(?<word>one|two|three|four|five|six|seven|eight|nine|ten)[ -]+(?:payload )?members?\b";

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

    /// <summary>Cardinals spelled the way prose spells them, for the arities a seam record reaches.</summary>
    private static readonly Dictionary<int, string> NumberWords = new()
    {
        [1] = "one",
        [2] = "two",
        [3] = "three",
        [4] = "four",
        [5] = "five",
        [6] = "six",
        [7] = "seven",
        [8] = "eight",
        [9] = "nine",
        [10] = "ten",
    };

    [Fact]
    public void FS_07_section_1_declares_every_member_with_the_signature_this_assembly_compiled()
    {
        Dictionary<string, string> published = Declarations(InterfaceBody());

        foreach (MethodInfo method in typeof(IPdfEmitter).GetMethods(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Assert.True(
                published.TryGetValue(method.Name, out string? declared),
                $"FS-07 §1 no longer declares '{method.Name}'.");

            Assert.Equal(Spell(method), declared);
        }

        Assert.Equal(16, published.Count);
    }

    [Fact]
    public void FS_07_section_1_declares_the_metadata_record_with_the_members_it_compiled()
    {
        string section = Section(ContractSection);
        int start = section.IndexOf("public sealed record PdfDocMeta(", StringComparison.Ordinal);
        Assert.True(start >= 0, "FS-07 §1 no longer declares `public sealed record PdfDocMeta(`");

        int end = section.IndexOf(");", start, StringComparison.Ordinal);
        Assert.True(end > start, "FS-07 §1's PdfDocMeta declaration is unterminated");

        string declared = Normalise(StripComments(
            section[(start + "public sealed record PdfDocMeta(".Length)..end]));

        ConstructorInfo constructor = Assert.Single(typeof(PdfDocMeta).GetConstructors());

        Assert.Equal(
            string.Join(", ", constructor.GetParameters().Select(Spell)),
            declared);
    }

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
    public void The_payload_remarks_state_one_member_cardinal_and_it_is_the_records_own()
    {
        // RE-862. The test above pins the arity; the remarks transcribe it in prose ("Its six
        // members are ... six payload members"). Nothing held those two together, and they have
        // already parted once: RE-765 grew the record from four members to six, corrected the
        // sentence at the top of that paragraph, and left "the four-member copy is made there" six
        // lines below — one paragraph, two cardinals, and no test able to see either. Spelling the
        // expected word out of the constructor is what stops this pin going stale with the record
        // it describes; the `///` markers go first because the phrase wraps across them.
        int arity = Assert.Single(typeof(PdfFontPayload).GetConstructors()).GetParameters().Length;

        Assert.True(
            NumberWords.TryGetValue(arity, out string? expected),
            $"PdfFontPayload takes {arity} members, which this test cannot spell. Extend "
            + "NumberWords — the arity and the prose must never be spelled apart.");

        string prose = Normalise(
            SpecFixtures.ReadRepositoryText(PayloadSource).Replace("///", " ", StringComparison.Ordinal));

        string stated = string.Join(
            ", ",
            Regex.Matches(prose, MemberCardinal, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                .Select(static match => match.Groups["word"].Value)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase));

        // Equality rather than containment, and it bites in both directions on purpose: an empty
        // reading is remarks that stopped stating the cardinal, and a second entry is the RE-765
        // shape — two numbers for one record, in one file, both reading as current.
        Assert.True(
            string.Equals(expected, stated, StringComparison.OrdinalIgnoreCase),
            $"PdfFontPayload has {arity} members, so {PayloadSource}'s remarks must state "
            + $"'{expected}' and nothing else. They state '{stated}'.");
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

    /// <summary>Every <c>name -&gt; declaration</c> pair inside §1's interface body.</summary>
    /// <param name="body">The interface body, comments and all.</param>
    /// <returns>The declarations, keyed by member name.</returns>
    private static Dictionary<string, string> Declarations(string body)
    {
        Dictionary<string, string> declarations = [];

        foreach (string statement in StripComments(body).Split(';'))
        {
            string declaration = Normalise(statement);
            int open = declaration.IndexOf('(', StringComparison.Ordinal);
            if (open <= 0 || !declaration.EndsWith(')'))
            {
                continue;
            }

            int begin = open;
            while (begin > 0 && (char.IsLetterOrDigit(declaration[begin - 1]) || declaration[begin - 1] == '_'))
            {
                begin--;
            }

            declarations[declaration[begin..open]] = declaration;
        }

        return declarations;
    }

    /// <summary>§1's <c>IPdfEmitter</c> body, from its opening brace to the end of the code fence.</summary>
    /// <returns>The body text.</returns>
    private static string InterfaceBody()
    {
        string section = Section(ContractSection);
        int start = section.IndexOf("public interface IPdfEmitter", StringComparison.Ordinal);
        Assert.True(start >= 0, "FS-07 §1 no longer declares `public interface IPdfEmitter`");

        int open = section.IndexOf('{', start);
        Assert.True(open > start, "FS-07 §1's interface declaration has no body");

        int fence = section.IndexOf("```", open, StringComparison.Ordinal);
        Assert.True(fence > open, "FS-07 §1's interface block is unterminated");

        return section[(open + 1)..fence];
    }

    /// <summary>Text without its <c>//</c> line comments or <c>/* */</c> block comments.</summary>
    /// <param name="text">The text to strip.</param>
    /// <returns>The stripped text.</returns>
    private static string StripComments(string text)
    {
        List<string> lines = [];

        foreach (string raw in text.Split('\n'))
        {
            int comment = raw.IndexOf("//", StringComparison.Ordinal);
            lines.Add(comment >= 0 ? raw[..comment] : raw);
        }

        string stripped = string.Join('\n', lines);

        int block;
        while ((block = stripped.IndexOf("/*", StringComparison.Ordinal)) >= 0)
        {
            int close = stripped.IndexOf("*/", block, StringComparison.Ordinal);
            Assert.True(close > block, "FS-07 §1 has an unterminated block comment");
            stripped = stripped[..block] + stripped[(close + 2)..];
        }

        return stripped;
    }

    /// <summary>Text with every run of whitespace collapsed to one space, and trimmed.</summary>
    /// <param name="text">The text to normalise.</param>
    /// <returns>The normalised text.</returns>
    private static string Normalise(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>One numbered section of FS-07, from its heading to the next one.</summary>
    /// <param name="heading">The exact heading line.</param>
    /// <returns>The section text.</returns>
    private static string Section(string heading)
    {
        string document = SpecFixtures.ReadRepositoryText(Fs07).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{Fs07} no longer has the heading '{heading}'");

        int next = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return next < 0 ? document[start..] : document[start..next];
    }
}
