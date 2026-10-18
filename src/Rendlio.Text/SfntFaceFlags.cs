namespace Rendlio.Text;

/// <summary>
/// The two bit fields FS-06 §1 reads off a face: its style (<c>OS/2.fsSelection</c> or
/// <c>head.macStyle</c>) and its embedding permission (<c>OS/2.fsType</c>).
/// </summary>
/// <remarks>
/// <para>
/// Facts only, like <see cref="SfntNames"/>. What a style match <em>is</em>, and what a restricted
/// face causes, are FS-06 §1's rules and live with the resolver.
/// </para>
/// <para>
/// <b>Which of the two style sources is read.</b> FS-06 §1 writes them as
/// "<c>OS/2.fsSelection</c>/<c>head.macStyle</c>" and does not say what to do when a font declares
/// both and they disagree (FS-06 OPEN-9). This reader takes <c>fsSelection</c> whenever the font
/// carries an <c>OS/2</c> table long enough to hold it, and <c>head.macStyle</c> otherwise — so
/// every font has an answer, including the pre-<c>OS/2</c> TrueType faces that have only
/// <c>macStyle</c>, and the answer does not depend on which table happened to be looked at first.
/// </para>
/// </remarks>
internal readonly struct SfntFaceFlags
{
    /// <summary><c>OS/2.fsSelection</c> bit 0 — ITALIC.</summary>
    private const int FsSelectionItalic = 0x0001;

    /// <summary><c>OS/2.fsSelection</c> bit 5 — BOLD.</summary>
    private const int FsSelectionBold = 0x0020;

    /// <summary><c>head.macStyle</c> bit 0 — Bold.</summary>
    private const int MacStyleBold = 0x0001;

    /// <summary><c>head.macStyle</c> bit 1 — Italic.</summary>
    private const int MacStyleItalic = 0x0002;

    /// <summary>
    /// <c>OS/2.fsType</c> bit 1 (0x0002) — restricted licence embedding, the bit FS-06 §1's gate
    /// names.
    /// </summary>
    private const int FsTypeRestricted = 0x0002;

    /// <summary><c>OS/2.fsType</c> bit 3 (0x0008) — editable embedding.</summary>
    private const int FsTypeEditable = 0x0008;

    /// <summary>Offset of <c>macStyle</c> within <c>head</c>.</summary>
    private const int HeadMacStyleOffset = 44;

    /// <summary>Offset of <c>fsType</c> within <c>OS/2</c>.</summary>
    private const int Os2FsTypeOffset = 8;

    /// <summary>Offset of <c>fsSelection</c> within <c>OS/2</c>.</summary>
    private const int Os2FsSelectionOffset = 62;

    /// <summary>Bytes an <c>OS/2</c> table needs to carry <c>fsSelection</c>.</summary>
    private const int Os2FsSelectionEnd = Os2FsSelectionOffset + 2;

    private SfntFaceFlags(bool bold, bool italic, bool embeddingRestricted)
    {
        Bold = bold;
        Italic = italic;
        EmbeddingRestricted = embeddingRestricted;
    }

    /// <summary>Whether the face declares itself bold.</summary>
    internal bool Bold { get; }

    /// <summary>Whether the face declares itself italic.</summary>
    internal bool Italic { get; }

    /// <summary>
    /// Whether FS-06 §1's fsType gate rejects this face: <c>OS/2.fsType</c> has the restricted
    /// bit set and neither the installable nor the editable bit.
    /// </summary>
    /// <remarks>
    /// Installable embedding is the <em>absence</em> of every licence bit, so it cannot co-occur
    /// with the restricted bit; the clause is carried from the FS's wording rather than because a
    /// font can satisfy both. A font with no <c>OS/2</c> table declares no permission at all and is
    /// not rejected — the gate names a bit, and an absent table does not set it. The bundled faces
    /// are OFL and always eligible (FS-06 §1, §2), which this reader gets right by reading their
    /// own <c>fsType</c> rather than by exempting them.
    /// </remarks>
    internal bool EmbeddingRestricted { get; }

    /// <summary>
    /// Reads the style and embedding bits of one font.
    /// </summary>
    /// <param name="font">The font to read.</param>
    /// <returns>The flags.</returns>
    /// <exception cref="SfntFormatException">
    /// The font declares no <c>head</c> table, or an <c>OS/2</c> or <c>head</c> table too short for
    /// the fields it claims to have.
    /// </exception>
    internal static SfntFaceFlags Read(SfntFont font)
    {
        ArgumentNullException.ThrowIfNull(font);

        bool hasOs2 = font.TryGetTable(SfntFont.Os2Tag, out SfntTable os2);
        bool restricted = false;
        if (hasOs2)
        {
            int fsType = os2.ReadUInt16(Os2FsTypeOffset);
            restricted = (fsType & FsTypeRestricted) != 0 && (fsType & FsTypeEditable) == 0;
        }

        if (hasOs2 && os2.Length >= Os2FsSelectionEnd)
        {
            int fsSelection = os2.ReadUInt16(Os2FsSelectionOffset);
            return new SfntFaceFlags(
                (fsSelection & FsSelectionBold) != 0,
                (fsSelection & FsSelectionItalic) != 0,
                restricted);
        }

        int macStyle = font.GetTable(SfntFont.HeadTag).ReadUInt16(HeadMacStyleOffset);
        return new SfntFaceFlags(
            (macStyle & MacStyleBold) != 0,
            (macStyle & MacStyleItalic) != 0,
            restricted);
    }
}
