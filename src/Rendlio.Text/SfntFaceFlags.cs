namespace Rendlio.Text;

/// <summary>
/// The fields FS-06 §1 reads off a face: its style (<c>OS/2.fsSelection</c> or
/// <c>head.macStyle</c>), its embedding permission (<c>OS/2.fsType</c>), and the two
/// classification fields step 5b reads when a family is present but unusable
/// (<c>OS/2.sFamilyClass</c> and <c>OS/2.panose</c>).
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

    /// <summary>Offset of <c>sFamilyClass</c> within <c>OS/2</c>.</summary>
    private const int Os2FamilyClassOffset = 30;

    /// <summary>Offset of the ten <c>panose</c> bytes within <c>OS/2</c>.</summary>
    private const int Os2PanoseOffset = 32;

    /// <summary>How many bytes <c>panose</c> carries.</summary>
    private const int PanoseLength = 10;

    /// <summary>Bytes an <c>OS/2</c> table needs to carry all of <c>panose</c>.</summary>
    private const int Os2PanoseEnd = Os2PanoseOffset + PanoseLength;

    private SfntFaceFlags(
        bool bold,
        bool italic,
        bool embeddingRestricted,
        int familyClass,
        int panoseFamilyType,
        int panoseSerifStyle,
        int panoseProportion)
    {
        Bold = bold;
        Italic = italic;
        EmbeddingRestricted = embeddingRestricted;
        FamilyClass = familyClass;
        PanoseFamilyType = panoseFamilyType;
        PanoseSerifStyle = panoseSerifStyle;
        PanoseProportion = panoseProportion;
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
    /// The <b>high byte</b> of <c>OS/2.sFamilyClass</c> — the IBM font class, 0 to 14 — or 0 for a
    /// face with no <c>OS/2</c> table long enough to carry it.
    /// </summary>
    /// <remarks>
    /// The low byte is the subclass and is deliberately dropped: FS-06 §1 step 5b decides between
    /// serif, monospace and sans, and every subclass of one class answers that question the same
    /// way. 0 is "no classification" in the specification as well as this reader's answer for an
    /// absent table, which is the same outcome for step 5b — neither says anything, and both fall
    /// through to the next signal.
    /// </remarks>
    internal int FamilyClass { get; }

    /// <summary><c>panose[0]</c>, <c>bFamilyType</c>. 0 for a face carrying no <c>panose</c>.</summary>
    internal int PanoseFamilyType { get; }

    /// <summary><c>panose[1]</c>, <c>bSerifStyle</c>. 0 for a face carrying no <c>panose</c>.</summary>
    internal int PanoseSerifStyle { get; }

    /// <summary><c>panose[3]</c>, <c>bProportion</c>. 0 for a face carrying no <c>panose</c>.</summary>
    internal int PanoseProportion { get; }

    /// <summary>
    /// Reads the style, embedding and classification fields of one font.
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

        // Each classification field is read only from a table long enough to hold it, separately
        // from the style fields further along: a short OS/2 is a face that says less, not one whose
        // earlier bytes stop meaning what they mean.
        int familyClass = hasOs2 && os2.Length >= Os2FamilyClassOffset + sizeof(short)
            ? (os2.ReadInt16(Os2FamilyClassOffset) >> 8) & 0xFF
            : 0;

        int panoseFamilyType = 0;
        int panoseSerifStyle = 0;
        int panoseProportion = 0;
        if (hasOs2 && os2.Length >= Os2PanoseEnd)
        {
            ReadOnlySpan<byte> panose = os2.ReadBytes(Os2PanoseOffset, PanoseLength);
            panoseFamilyType = panose[0];
            panoseSerifStyle = panose[1];
            panoseProportion = panose[3];
        }

        if (hasOs2 && os2.Length >= Os2FsSelectionEnd)
        {
            int fsSelection = os2.ReadUInt16(Os2FsSelectionOffset);
            return new SfntFaceFlags(
                (fsSelection & FsSelectionBold) != 0,
                (fsSelection & FsSelectionItalic) != 0,
                restricted,
                familyClass,
                panoseFamilyType,
                panoseSerifStyle,
                panoseProportion);
        }

        int macStyle = font.GetTable(SfntFont.HeadTag).ReadUInt16(HeadMacStyleOffset);
        return new SfntFaceFlags(
            (macStyle & MacStyleBold) != 0,
            (macStyle & MacStyleItalic) != 0,
            restricted,
            familyClass,
            panoseFamilyType,
            panoseSerifStyle,
            panoseProportion);
    }
}
