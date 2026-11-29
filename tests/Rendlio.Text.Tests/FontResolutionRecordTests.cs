using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// The FS-06 §1 record types, held to the three claims their own documentation makes about them.
/// <para>
/// They are data holders, so most of what could be asserted here would be asserting that the C#
/// compiler works. What is worth pinning is the small set of behaviours the rest of FS-06 is built
/// on and that a later, well-meaning edit could quietly remove: the memoisation key's equality, the
/// resolution order encoded in <see cref="FontSource"/>, and the one place where record equality
/// does <b>not</b> mean what a reader expects.
/// </para>
/// </summary>
public sealed class FontResolutionRecordTests
{
    [Fact]
    public void FontKey_equality_and_hashing_are_by_value_and_ordinal()
    {
        // FS-06 §1: "Resolution is memoised per conversion in Dictionary<FontKey, ResolvedFont>."
        // That sentence only holds if two separately-constructed keys for the same request are the
        // same dictionary key — and if two keys differing only in case are NOT, because §1 puts
        // case-folding in the matcher, where it can also decide what a match means, rather than in
        // the key, where it would rewrite the family name the compat report shows the user.
        FontKey first = new("Calibri", Bold: false, Italic: false);
        FontKey second = new("Calibri", Bold: false, Italic: false);

        second.ShouldBe(first);
        second.GetHashCode().ShouldBe(first.GetHashCode());

        Dictionary<FontKey, int> memo = new() { [first] = 1 };
        memo.ContainsKey(second).ShouldBeTrue();

        // Ordinal, not case-insensitive: a folded key would lose the requested spelling.
        memo.ContainsKey(new FontKey("calibri", Bold: false, Italic: false)).ShouldBeFalse();
        memo.ContainsKey(new FontKey("Calibri", Bold: true, Italic: false)).ShouldBeFalse();
        memo.ContainsKey(new FontKey("Calibri ", Bold: false, Italic: false)).ShouldBeFalse();
    }

    [Fact]
    public void FontSource_members_are_declared_in_the_FS06_section_1_resolution_order()
    {
        // §1's resolution order is numbered 1-6 with a 5b between the last two, and "first hit
        // wins". Declaring the enum in that order is what lets a reader — and a later comparison —
        // treat the numeric value as "how far down the chain we had to go". Reordering the members
        // would silently renumber a type that FS-09's report serialization and the §3 substitution
        // table both switch on.
        //
        // FamilyClass was INSERTED rather than appended, which renumbered LastResort from 5 to 6
        // (ADR-018). That is a breaking change to a public enum for anyone who stored the number,
        // and it is the right one: the order is the FS's, the FS puts 5b before the last resort,
        // and an enum whose numbering had stopped meaning "how far down" would be worth nothing to
        // the comparison below.
        Enum.GetValues<FontSource>().ShouldBe(
        [
            FontSource.UserDir,          // 1.  --fonts-dir / RENDLIO_FONTS_DIR
            FontSource.System,           // 2.  --use-system-fonts
            FontSource.Bundled,          // 3.  FS-06 §2
            FontSource.MetricSubstitute, // 4.  FS-06 §3
            FontSource.ScriptFallback,   // 5.  FS-06 §6 step 5
            FontSource.FamilyClass,      // 5b. FS-06 §1's family-class fallback
            FontSource.LastResort,       // 6.  bundled Carlito Regular
        ]);

        // And the other end of the order, asserted the same way: whatever is added later, the last
        // resort stays last, because §1 ends there and "how far down" has to have a bottom.
        ((int)FontSource.LastResort).ShouldBe(Enum.GetValues<FontSource>().Length - 1);
        ((int)FontSource.LastResort).ShouldBeGreaterThan((int)FontSource.FamilyClass);

        // The two the sandbox removes are the two at the top (FS-12 §16.1-2, §12.4), so "sandbox
        // resolution starts at step 3" is expressible as a comparison rather than a second list.
        ((int)FontSource.Bundled).ShouldBeGreaterThan((int)FontSource.System);
        ((int)FontSource.System).ShouldBeGreaterThan((int)FontSource.UserDir);
    }

    [Fact]
    public void ResolvedFont_compares_its_font_bytes_by_reference_not_by_content()
    {
        // Documented on the record, and worth an executable statement because it is the opposite
        // of what "record equality is value equality" leads a reader to expect: byte[] is a
        // reference type with reference equality, so two resolutions of the same face from two
        // reads are NOT equal. Anything asking "are these the same font bytes" compares
        // SourceSha256 — the value that reaches IR fonts[].sourceSha256 (FS-08 §3).
        const string Digest = "f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595";
        FontKey requested = new("Calibri", Bold: false, Italic: false);

        ResolvedFont fromOneRead = Resolved(requested, [1, 2, 3], Digest);
        ResolvedFont fromAnotherRead = Resolved(requested, [1, 2, 3], Digest);

        fromAnotherRead.ShouldNotBe(fromOneRead);
        fromAnotherRead.SourceSha256.ShouldBe(fromOneRead.SourceSha256);

        // Same array instance, and the record behaves as a reader expects again.
        byte[] shared = [1, 2, 3];
        Resolved(requested, shared, Digest).ShouldBe(Resolved(requested, shared, Digest));
    }

    [Fact]
    public void ResolvedFont_records_the_substitution_FS06_section_1_would_report()
    {
        // The §3 Calibri row, as a resolved font: family not honoured, so UsedFamily differs from
        // the request and SubstitutionReason carries one of the three spellings §1's reporting
        // contract admits in fonts.substitutions[].reason. The null case is the other half — a
        // request that was honoured has no report row and no W5xxx.
        ResolvedFont substituted = new(
            IrFontId: 0,
            Requested: new FontKey("Calibri", Bold: false, Italic: false),
            UsedFamily: "Carlito",
            UsedBold: false,
            UsedItalic: false,
            Source: FontSource.MetricSubstitute,
            SubstitutionReason: "metric-substitute",
            FontBytes: [],
            SourceSha256: new string('0', 64),
            Synthetic: SyntheticStyle.None);

        substituted.UsedFamily.ShouldNotBe(substituted.Requested.Family);
        substituted.SubstitutionReason.ShouldBeOneOf("metric-substitute", "fallback", "missing-default");

        ResolvedFont honoured = substituted with
        {
            Requested = new FontKey("Carlito", Bold: false, Italic: false),
            Source = FontSource.Bundled,
            SubstitutionReason = null,
        };

        honoured.UsedFamily.ShouldBe(honoured.Requested.Family);
        honoured.SubstitutionReason.ShouldBeNull();
    }

    private static ResolvedFont Resolved(FontKey requested, byte[] bytes, string digest) =>
        new(
            IrFontId: 0,
            Requested: requested,
            UsedFamily: "Carlito",
            UsedBold: false,
            UsedItalic: false,
            Source: FontSource.MetricSubstitute,
            SubstitutionReason: "metric-substitute",
            FontBytes: bytes,
            SourceSha256: digest,
            Synthetic: SyntheticStyle.None);
}
