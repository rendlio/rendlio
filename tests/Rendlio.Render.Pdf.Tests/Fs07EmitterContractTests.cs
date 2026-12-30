using System.Reflection;
using System.Xml.Linq;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The FS-07 §1 contract itself: what it declares, what it is allowed to name, and that FS-07's
/// text and this assembly still say the same thing.
/// </summary>
/// <remarks>
/// <para>
/// ADR-001's claim is that the engine targets an interface and PdfSharp is swappable. That claim is
/// only worth something if a second implementation is writable without reaching for the layers
/// PdfSharp would sit beside, so the load-bearing assertion here is the type census: every type
/// this contract names comes from <c>Rendlio.Ir</c>, from this assembly, or from the BCL — nothing
/// above stage 6 (FS-00 §3 R1, §4).
/// </para>
/// <para>
/// The doc assertions exist because the type-reuse decision and the home of
/// <c>GlyphPlacement</c> were the two things the FS text left implicit. Written down once and never
/// checked, they drift; this is what holds FS-07 to what shipped.
/// </para>
/// </remarks>
public class Fs07EmitterContractTests
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>The opaque two-page fixture, whose display list needs no font payload.</summary>
    private const string Fixture = "PDF/deterministic-double-run";

    private const string ContractSection = "## 1. IPdfEmitter contract";

    private const string OperatorSection = "## 4. Op → PDF operator mapping";

    /// <summary>The members FS-07 §1 declares, in the order it declares them.</summary>
    private static readonly string[] Section1Members =
    [
        nameof(IPdfEmitter.BeginDoc),
        nameof(IPdfEmitter.EmbedFont),
        nameof(IPdfEmitter.RegisterImage),
        nameof(IPdfEmitter.BeginPage),
        nameof(IPdfEmitter.Save),
        nameof(IPdfEmitter.Restore),
        nameof(IPdfEmitter.ClipRect),
        nameof(IPdfEmitter.FillRect),
        nameof(IPdfEmitter.FillPath),
        nameof(IPdfEmitter.StrokePath),
        nameof(IPdfEmitter.Line),
        nameof(IPdfEmitter.TextRun),
        nameof(IPdfEmitter.Image),
        nameof(IPdfEmitter.Link),
        nameof(IPdfEmitter.EndPage),
        nameof(IPdfEmitter.EndDoc),
    ];

    /// <summary>
    /// Every type this assembly publishes: the seam, the shapes the seam names, the driver that
    /// plays an IR document into one, the two types FS-07 §8.4 states as the Flate seam, the two
    /// the engine has to call from outside — <see cref="PdfWarnings"/> for the table it composes and
    /// <see cref="PdfSizeBudget"/> for the FS-07 §12 rule it applies after the write — the third
    /// for the same reason (<see cref="PdfNotdefPlaceholders"/>, FS-07 §7 row 5's W7002 and W7004,
    /// read off the two tallies the emission kept), a fourth for the same reason again
    /// (<see cref="PdfImageReport"/>, FS-07 §6's occurrences and its W7003 and W7006, read off the
    /// decisions <c>RegisterImage</c> made) together with the two shapes its signature and
    /// <c>PdfSharpEmitter.ImageOutcomes</c> name (<see cref="PdfImageOutcome"/>,
    /// <see cref="PdfImageFallback"/>), the M1
    /// implementation of the seam, and the one date type FS-07 §8.1's pinned instant lives on.
    /// Everything else in here — the operator writer, the number formatter, the RFC 1951 pieces,
    /// the §8.3 slot table, the post-save byte reader, the §8.2 UUID derivation — is machinery
    /// behind them and is <see langword="internal"/>, which is what keeps ADR-001's swap a swap
    /// rather than a rewrite of whatever a consumer bound to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="PdfSharpEmitter"/> is public because ADR-001's decision line is that the M1
    /// emitter is reached through <see cref="IPdfEmitter"/> and <c>Rendlio.Engine</c> is the caller
    /// that constructs one — a concrete implementation nobody outside the assembly can name is an
    /// interface with no producer. Its <em>name</em> carries the library and its signatures do not:
    /// <c>Fs07PdfSharpContainmentTests</c> is what holds ADR-001's "no PdfSharp type may leak
    /// outside <c>src/Rendlio.Render.Pdf</c>" to the exported surface.
    /// </para>
    /// <para>
    /// <see cref="PdfDates"/> is public for one member: FS-07 §8.1's instant, which the caller that
    /// builds <see cref="PdfDocMeta"/> needs and which §7 row 2 requires DocInfo and XMP to agree
    /// about. A second spelling of <c>2000-01-01T00:00:00Z</c> in the engine is a second answer to
    /// one question.
    /// </para>
    /// </remarks>
    private static readonly string[] PublishedTypes =
    [
        nameof(IFlate),
        nameof(IPdfEmitter),
        nameof(IrPlayback),
        nameof(PdfDates),
        nameof(PdfDocMeta),
        nameof(PdfFontPayload),
        nameof(PdfImageFallback),
        nameof(PdfImageOutcome),
        nameof(PdfImageReport),
        nameof(PdfNotdefPlaceholders),
        nameof(PdfProfile),
        nameof(PdfSharpEmitter),
        nameof(PdfSizeBudget),
        nameof(PdfWarnings),
        nameof(PinnedFlate),
    ];

    /// <summary>
    /// The projects an emitter may never reach: each is at or above stage 5, or drags one that is.
    /// <c>Rendlio.Text</c> is the one that would actually be convenient — it owns the font subsets
    /// <c>EmbedFont</c> takes — and it is the reason <see cref="PdfFontPayload"/> exists.
    /// </summary>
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

    [Fact]
    public void The_contract_is_a_public_disposable_interface()
    {
        // Disposable because an emitter holds the document under construction. Public because
        // ADR-001 requires a second implementation to be writable outside this assembly.
        Assert.True(typeof(IPdfEmitter).IsInterface);
        Assert.True(typeof(IPdfEmitter).IsPublic);
        Assert.Contains(typeof(IDisposable), typeof(IPdfEmitter).GetInterfaces());
    }

    [Fact]
    public void The_assembly_publishes_the_seam_and_nothing_behind_it()
    {
        // An allowlist of what is public, not a denylist of what must not be: a denylist only ever
        // fails for the machinery someone thought to name in it, which is how an operator-text
        // writer and a number formatter came to be public beside Fs07FlateContractTests' four RFC
        // 1951 names without anything going red. This census fails for the *next* machinery type
        // instead of the one after it — and a type added here is a decision to publish it, which at
        // M4 is FS-14's baseline and a breaking change to move.
        string[] exported =
        [
            .. typeof(IPdfEmitter).Assembly
                .GetExportedTypes()
                .Select(static type => type.Name)
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(PublishedTypes.OrderBy(static name => name, StringComparer.Ordinal), exported);
    }

    [Fact]
    public void The_published_implementation_is_one_a_consumer_can_construct_and_drive()
    {
        // The census above pins the NAME PdfSharpEmitter as exported; it says nothing about whether
        // anything outside this assembly can make one. Rendlio.Render.Pdf.csproj grants
        // InternalsVisibleTo to this test project, so turning the two constructors internal would
        // leave every other row in the suite green while the shipped package exported an
        // IPdfEmitter implementation no consumer can instantiate. That is FS-07 §8's document layer
        // undone rather than delivered, and a breaking change nothing else here would report. So
        // this row reaches the type the way a consumer does: through GetExportedTypes, through a
        // public constructor whose parameters are themselves visible outside their assembly, and
        // then through the interface and IrPlayback alone.
        Type[] implementations =
        [
            .. typeof(IPdfEmitter).Assembly
                .GetExportedTypes()
                .Where(static type => type is { IsClass: true, IsAbstract: false }
                    && typeof(IPdfEmitter).IsAssignableFrom(type))
                .OrderBy(static type => type.Name, StringComparer.Ordinal),
        ];

        Type implementation = Assert.Single(implementations);
        Assert.Equal(nameof(PdfSharpEmitter), implementation.Name);

        ConstructorInfo[] constructors = implementation.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        Assert.NotEmpty(constructors);
        Assert.All(constructors, constructor => Assert.All(
            constructor.GetParameters(),
            parameter => Assert.True(
                parameter.ParameterType.IsVisible,
                $"a public constructor of {implementation.Name} takes {parameter.ParameterType.Name}, "
                + "which is not visible outside its assembly, so no consumer can call it")));

        ConstructorInfo[] fromDocument =
        [
            .. constructors.Where(static candidate =>
                candidate.GetParameters() is [ParameterInfo only] && only.ParameterType == typeof(DocumentIr)),
        ];

        // Driven end to end through the two public entry points a consumer has — the constructor
        // above and IrPlayback.Play — and compared against the file the rest of the suite measures,
        // so what this proves reachable is the same document and not a second one that merely
        // parses.
        DocumentIr document = PdfEmission.Input(Fixture);
        DocumentIr played = document with { Meta = document.Meta with { Deterministic = true } };
        byte[] consumed;

        using (var emitter = (IPdfEmitter)Assert.Single(fromDocument).Invoke([document])!)
        {
            consumed = IrPlayback.Play(
                played,
                emitter,
                PdfEmission.DeterministicMeta(document),
                PdfProfile.Pdf17,
                SpecFixtures.PayloadsFor(played));
        }

        Assert.Equal("%PDF-1."u8.ToArray(), consumed[..7]);
        Assert.Equal(PdfEmission.Emit(document), consumed);
    }

    [Fact]
    public void The_contract_declares_exactly_the_members_section_1_names()
    {
        string[] declared =
        [
            .. typeof(IPdfEmitter)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(static method => method.Name)
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(Section1Members.OrderBy(static name => name, StringComparer.Ordinal), declared);
    }

    [Fact]
    public void FS_07_section_1_publishes_the_members_this_assembly_declares()
    {
        // The FS text is the requirement (FS-00 §12), so a member that exists in only one of the
        // two places is a defect wherever it is missing. This is the only thing holding the §1
        // block and the compiled interface together.
        List<string> published = PublishedMembers();

        Assert.Equal(Section1Members, published);
    }

    [Fact]
    public void Every_type_the_contract_names_is_the_IR_the_BCL_or_this_assembly()
    {
        // The bar the type-reuse decision had to clear: a second IPdfEmitter must be writable
        // against these shapes without referencing anything above stage 6. Reading the census off
        // the signatures is what makes that a fact about the code rather than an intention.
        int inspected = 0;

        foreach (MethodInfo method in typeof(IPdfEmitter).GetMethods(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            foreach (Type type in Flatten(method.ReturnType).Concat(
                method.GetParameters().SelectMany(static parameter => Flatten(parameter.ParameterType))))
            {
                inspected++;
                Assert.True(
                    IsAllowed(type),
                    $"{method.Name} names {type.FullName} from {type.Assembly.GetName().Name}, which "
                    + "is neither Rendlio.Ir, the BCL, nor Rendlio.Render.Pdf — so this contract can "
                    + "no longer be implemented without reaching above stage 6 (FS-00 §3 R1).");
            }
        }

        // A census that walked nothing would pass silently; fifteen members carry more than this.
        Assert.True(inspected > 30, $"the census only inspected {inspected} types");
    }

    [Fact]
    public void The_contract_binds_the_FS_08_types_rather_than_restating_them()
    {
        // Named individually, because "nothing above stage 6" would also be satisfied by six
        // FS-07-local shapes declared in this assembly. The decision was to bind FS-08's.
        Assert.Equal(typeof(IrRect), Parameter(nameof(IPdfEmitter.ClipRect), "rect").ParameterType);
        Assert.Equal(typeof(uint), Parameter(nameof(IPdfEmitter.FillRect), "rgba").ParameterType);
        Assert.Equal(
            typeof(IReadOnlyList<IrPathSeg>),
            Parameter(nameof(IPdfEmitter.FillPath), "path").ParameterType);
        Assert.Equal(typeof(IrFillRule), Parameter(nameof(IPdfEmitter.FillPath), "fillRule").ParameterType);
        Assert.Equal(typeof(IrTextOp), Parameter(nameof(IPdfEmitter.TextRun), "run").ParameterType);
        Assert.Equal(typeof(IrImage), Parameter(nameof(IPdfEmitter.RegisterImage), "payload").ParameterType);
        Assert.Equal(typeof(IrLineCap), Parameter(nameof(IPdfEmitter.StrokePath), "cap").ParameterType);
        Assert.Equal(typeof(IrLineJoin), Parameter(nameof(IPdfEmitter.StrokePath), "join").ParameterType);

        // Resource ids are the IR's dense 0-based indices, not strings (FS-08 §3) — and EmbedFont
        // takes the fonts[] record itself rather than its id (§1 consequence 5, RE-688): the record
        // carries the Family that FS-06 §11.5's TAG+Family name needs beside the handed tag.
        Assert.Equal(typeof(IrFont), Parameter(nameof(IPdfEmitter.EmbedFont), "font").ParameterType);
        Assert.Equal(typeof(int), Parameter(nameof(IPdfEmitter.Image), "imageId").ParameterType);

        // Solid is an absent dash, never an empty one (FS-08 §3.1, §7).
        Assert.Equal(
            typeof(IReadOnlyList<double>),
            Parameter(nameof(IPdfEmitter.Line), "dash").ParameterType);
        Assert.True(IsNullableReference(Parameter(nameof(IPdfEmitter.Line), "dash")));
        Assert.True(IsNullableReference(Parameter(nameof(IPdfEmitter.StrokePath), "dash")));
    }

    [Fact]
    public void The_emitter_assembly_reaches_nothing_above_stage_6()
    {
        string[] referenced =
        [
            .. typeof(IPdfEmitter).Assembly
                .GetReferencedAssemblies()
                .Select(static reference => reference.Name ?? string.Empty),
        ];

        Assert.Contains("Rendlio.Ir", referenced);

        foreach (string forbidden in ForbiddenAssemblies)
        {
            Assert.DoesNotContain(forbidden, referenced);
        }
    }

    [Fact]
    public void The_emitter_project_declares_only_the_two_leaf_references()
    {
        // The runtime closure above only sees what the IL actually uses, so a reference added and
        // not yet called would not show up there. This reads the project file, which is where the
        // edge is declared. The analyzer reference every src project inherits lives in
        // src/Directory.Build.props, not here, so it is correctly absent.
        string[] declared =
        [
            .. XDocument
                .Load(SpecFixtures.ResolveRepositoryPath("src/Rendlio.Render.Pdf/Rendlio.Render.Pdf.csproj"))
                .Descendants()
                .Where(static element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
                .Select(static element => Path.GetFileNameWithoutExtension(
                    (element.Attribute("Include")?.Value ?? string.Empty).Replace('\\', '/')))
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(["Rendlio.Ir", "Rendlio.Report"], declared);
    }

    [Fact]
    public void The_profile_enum_carries_exactly_the_two_FS_07_profiles()
    {
        Assert.Equal([nameof(PdfProfile.Pdf17), nameof(PdfProfile.PdfA2b)], Enum.GetNames<PdfProfile>());
        Assert.Equal(PdfProfile.Pdf17, default);
    }

    [Fact]
    public void The_metadata_record_carries_section_1s_six_members_in_order()
    {
        ConstructorInfo constructor = Assert.Single(typeof(PdfDocMeta).GetConstructors());

        Assert.Equal(
            ["Title", "Producer", "Creator", "CreationDate", "ModDate", "DocumentId"],
            constructor.GetParameters().Select(static parameter => parameter.Name));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(17)]
    [InlineData(32)]
    public void The_metadata_record_refuses_a_document_id_that_is_not_sixteen_bytes(int length)
    {
        // FS-07 §8 item 2 makes it the first 16 bytes of a SHA-256, and every consumer — both /ID
        // entries, the XMP UUID with its RFC 4122 bits forced — reads a fixed count out of it. 32 is
        // in the set because handing over the whole digest is the obvious near miss.
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Meta(new byte[length]));

        Assert.Equal("DocumentId", thrown.ParamName);
        Assert.Contains("16 bytes", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_metadata_record_refuses_a_missing_document_id()
    {
        Assert.Equal("DocumentId", Assert.Throws<ArgumentNullException>(() => Meta(null!)).ParamName);
    }

    [Fact]
    public void The_metadata_record_keeps_the_check_across_a_with_expression()
    {
        // A `with` assigns the member directly, which is the way past a check written only in a
        // constructor body.
        PdfDocMeta meta = Meta(new byte[PdfDocMeta.DocumentIdLength]);

        Assert.Throws<ArgumentException>(() => meta with { DocumentId = new byte[8] });
        Assert.Equal(PdfDocMeta.DocumentIdLength, (meta with { Title = "other" }).DocumentId.Length);

        // The null branch of that same accessor, which nothing else reaches: construction's null
        // check lives in the field initialiser, and a `with` clones the field rather than re-running
        // it. Delete `value is null` from the init accessor and every other test in this assembly
        // stays green, while `DocumentId = null` on a clone turns into a NullReferenceException
        // out of the length test beside it instead of the documented ArgumentNullException.
        Assert.Equal(
            "DocumentId",
            Assert.Throws<ArgumentNullException>(() => meta with { DocumentId = null! }).ParamName);
    }

    [Fact]
    public void FS_07_section_1_records_which_FS_08_type_each_of_its_names_binds_to()
    {
        // The decision this front was told not to leave implicit. One line of §1 has to name both
        // halves of each pair, so a later reader finds the mapping where the signature is.
        string section = Section(ContractSection);

        (string Fs07Name, string Fs08Name)[] bindings =
        [
            ("RectPt", "IrRect"),
            ("PathPt", "IrPathSeg"),
            ("Rgba", "uint"),
            ("FillRule", "IrFillRule"),
            ("TextRunIr", "IrTextOp"),
            ("ImagePayload", "IrImage"),
        ];

        foreach ((string fs07Name, string fs08Name) in bindings)
        {
            Assert.True(
                section.Split('\n').Any(line =>
                    line.Contains(fs07Name, StringComparison.Ordinal)
                    && line.Contains(fs08Name, StringComparison.Ordinal)),
                $"FS-07 §1 no longer says that its '{fs07Name}' is FS-08's '{fs08Name}'. Without "
                + "the mapping the section names six types that do not exist, and the next reader "
                + "has to re-derive whether they were meant to be declared here.");
        }
    }

    [Fact]
    public void FS_07_section_4_says_where_the_shared_glyph_placement_lives()
    {
        // §4 makes GlyphPlacement.Resolve shared by the PDF and PNG paths, and PNG/pdf-raster-
        // agreement cannot hold if each side computes its own. Two stage-7 siblings cannot
        // reference each other, so the home has to be below both — and it has to be written down
        // before the child that implements Resolve picks one by default.
        string section = Section(OperatorSection);

        Assert.Contains("GlyphPlacement", section, StringComparison.Ordinal);
        Assert.Contains("Rendlio.Ir", section, StringComparison.Ordinal);
    }

    private static PdfDocMeta Meta(byte[] documentId) => new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: documentId);

    private static ParameterInfo Parameter(string method, string parameter) =>
        Assert.Single(
            typeof(IPdfEmitter).GetMethod(method)!.GetParameters(),
            candidate => string.Equals(candidate.Name, parameter, StringComparison.Ordinal));

    /// <summary>A type plus every type inside it, so a generic argument is censused too.</summary>
    /// <param name="type">The type to flatten.</param>
    /// <returns><paramref name="type"/> and its generic arguments, recursively.</returns>
    private static IEnumerable<Type> Flatten(Type type)
    {
        yield return type;

        foreach (Type argument in type.GetGenericArguments())
        {
            foreach (Type inner in Flatten(argument))
            {
                yield return inner;
            }
        }
    }

    private static bool IsAllowed(Type type)
    {
        string assembly = type.Assembly.GetName().Name ?? string.Empty;

        return string.Equals(assembly, "Rendlio.Ir", StringComparison.Ordinal)
            || string.Equals(assembly, "Rendlio.Render.Pdf", StringComparison.Ordinal)
            || string.Equals(assembly, "System.Private.CoreLib", StringComparison.Ordinal)
            || string.Equals(assembly, "System.Runtime", StringComparison.Ordinal)
            || assembly.StartsWith("System.", StringComparison.Ordinal);
    }

    /// <summary>Whether a reference-typed parameter is annotated <c>?</c> in the declaration.</summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <returns><see langword="true"/> when the nullable annotation is present.</returns>
    private static bool IsNullableReference(ParameterInfo parameter) =>
        new NullabilityInfoContext().Create(parameter).WriteState == NullabilityState.Nullable;

    /// <summary>The member names declared inside FS-07 §1's <c>IPdfEmitter</c> block, in order.</summary>
    /// <returns>The names.</returns>
    private static List<string> PublishedMembers()
    {
        string section = Section(ContractSection);
        int start = section.IndexOf("public interface IPdfEmitter", StringComparison.Ordinal);
        Assert.True(start >= 0, "FS-07 §1 no longer declares `public interface IPdfEmitter`");

        int fence = section.IndexOf("```", start, StringComparison.Ordinal);
        Assert.True(fence > start, "FS-07 §1's interface block is unterminated");

        List<string> members = [];
        foreach (string raw in section[start..fence].Split('\n'))
        {
            int comment = raw.IndexOf("//", StringComparison.Ordinal);
            string line = comment >= 0 ? raw[..comment] : raw;

            int open = line.IndexOf('(', StringComparison.Ordinal);
            if (open <= 0)
            {
                continue;
            }

            int end = open;
            int begin = end;
            while (begin > 0 && (char.IsLetterOrDigit(line[begin - 1]) || line[begin - 1] == '_'))
            {
                begin--;
            }

            if (begin < end)
            {
                members.Add(line[begin..end]);
            }
        }

        return members;
    }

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
