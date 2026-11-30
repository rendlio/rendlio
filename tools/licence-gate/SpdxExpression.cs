namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Just enough of an SPDX expression to answer one question: <em>is this expression satisfied by
/// the licences the policy says Rendlio relies on?</em>
/// <para>
/// <see cref="NuspecLicence.Permits"/> answers the same question for a NuGet package by comparing
/// the recorded licence against each disjunct, and that is enough there because no package in this
/// repo's graph has ever declared a conjunction. Cargo's <c>license</c> field has two spellings
/// that comparison cannot read. The legacy slash form — <c>MIT/Apache-2.0</c>, which six
/// <c>lexical-*</c> crates and <c>rustc-hash</c> still use — is a disjunction with no <c>OR</c> in
/// it. And a real conjunction is reached on the first tree this gate will ever police:
/// <c>unicode-ident</c> declares <c>(MIT OR Apache-2.0) AND Unicode-3.0</c>, which is satisfied by
/// <c>MIT AND Unicode-3.0</c> and by nothing shorter. Comparing strings there gives the wrong
/// answer in both directions — it would refuse a crate that is admissible, and it would accept
/// <c>Unicode-3.0</c> alone, which does not satisfy the MIT half.
/// </para>
/// <para>
/// So the expression is parsed and evaluated rather than matched: each identifier is true when the
/// relied-on set contains it, <c>AND</c> and <c>OR</c> are the obvious operators, and the whole
/// expression evaluating true means the relied-on set is a licence combination the crate actually
/// grants. Anything that does not parse is false, never an exception — an expression this reader
/// cannot understand must not be able to admit a crate.
/// </para>
/// <para>
/// The NuGet path deliberately keeps its own reader. Moving it onto this one would change what the
/// gate accepts for 150-odd recorded packages, which is a decision about those attestations rather
/// than a tidy-up of this file.
/// </para>
/// </summary>
internal static class SpdxExpression
{
    private const string And = "AND";
    private const string Or = "OR";
    private const string With = "WITH";

    /// <summary>
    /// Whether <paramref name="expression"/> is satisfied when exactly the licences named by
    /// <paramref name="reliedOn"/> are available. <paramref name="reliedOn"/> is a policy
    /// attestation, so it is a single id or a conjunction of them (<c>MIT AND Unicode-3.0</c>) —
    /// never a choice, because an attestation that still offered a choice would not have recorded
    /// one.
    /// </summary>
    internal static bool IsSatisfiedBy(string expression, string reliedOn)
    {
        var available = new HashSet<string>(Conjuncts(reliedOn), StringComparer.Ordinal);
        if (available.Count == 0)
        {
            return false;
        }

        string[] tokens = Tokenize(expression);
        int position = 0;
        bool value = ParseOr(tokens, ref position, available);
        return position == tokens.Length && value;
    }

    /// <summary>
    /// The individual licence ids of a policy attestation: <c>MIT</c> gives one,
    /// <c>MIT AND Unicode-3.0</c> gives two. Each is checked against
    /// <c>allowedLicences</c>/<c>bannedLicencePatterns</c> on its own, because a conjunction grants
    /// only what all of its parts grant — one banned conjunct bans the whole.
    /// </summary>
    internal static IReadOnlyList<string> Conjuncts(string reliedOn) =>
    [
        .. reliedOn
            .Split(' ' + And + ' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(static part => part.Trim('(', ')', ' '))
            .Where(static part => part.Length > 0),
    ];

    /// <summary>
    /// Splits into identifiers, operators and parentheses. <c>/</c> is Cargo's legacy spelling of
    /// <c>OR</c> and is tokenized as one, which is why <c>MIT/Apache-2.0</c> reads as a choice
    /// rather than as one unrecognised identifier.
    /// </summary>
    private static string[] Tokenize(string expression)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();

        void Flush()
        {
            if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }

        foreach (char character in expression)
        {
            switch (character)
            {
                case '(':
                case ')':
                    Flush();
                    tokens.Add(character.ToString());
                    break;

                case '/':
                    Flush();
                    tokens.Add(Or);
                    break;

                case ' ':
                case '\t':
                case '\r':
                case '\n':
                    Flush();
                    break;

                default:
                    current.Append(character);
                    break;
            }
        }

        Flush();
        return [.. tokens];
    }

    /// <summary><c>or := and ( 'OR' and )*</c> — <c>OR</c> binds loosest, as SPDX says.</summary>
    private static bool ParseOr(string[] tokens, ref int position, HashSet<string> available)
    {
        bool value = ParseAnd(tokens, ref position, available);
        while (position < tokens.Length && string.Equals(tokens[position], Or, StringComparison.Ordinal))
        {
            position++;

            // Never short-circuit: the right operand still has to be CONSUMED, or the caller's
            // "every token was read" check would reject an expression this reader understood.
            bool right = ParseAnd(tokens, ref position, available);
            value = value || right;
        }

        return value;
    }

    /// <summary><c>and := primary ( 'AND' primary )*</c>.</summary>
    private static bool ParseAnd(string[] tokens, ref int position, HashSet<string> available)
    {
        bool value = ParsePrimary(tokens, ref position, available);
        while (position < tokens.Length && string.Equals(tokens[position], And, StringComparison.Ordinal))
        {
            position++;
            bool right = ParsePrimary(tokens, ref position, available);
            value = value && right;
        }

        return value;
    }

    /// <summary>
    /// <c>primary := '(' or ')' | id ( 'WITH' id )?</c>. An identifier carrying an exception is one
    /// token for this purpose: <c>Apache-2.0 WITH LLVM-exception</c> is not <c>Apache-2.0</c>, and
    /// the tree where that matters (<c>rustix</c>, <c>linux-raw-sys</c>) offers a bare
    /// <c>Apache-2.0</c> beside it, which is the alternative the attestation names.
    /// </summary>
    private static bool ParsePrimary(string[] tokens, ref int position, HashSet<string> available)
    {
        if (position >= tokens.Length)
        {
            return false;
        }

        string token = tokens[position];
        if (string.Equals(token, "(", StringComparison.Ordinal))
        {
            position++;
            bool value = ParseOr(tokens, ref position, available);
            if (position < tokens.Length && string.Equals(tokens[position], ")", StringComparison.Ordinal))
            {
                position++;
                return value;
            }

            // Unbalanced: leave the position where it is so the caller's token check fails and the
            // whole expression reads as unsatisfied.
            return false;
        }

        if (string.Equals(token, ")", StringComparison.Ordinal)
            || string.Equals(token, And, StringComparison.Ordinal)
            || string.Equals(token, Or, StringComparison.Ordinal))
        {
            return false;
        }

        position++;
        string identifier = token;
        if (position + 1 < tokens.Length && string.Equals(tokens[position], With, StringComparison.Ordinal))
        {
            identifier = $"{token} {With} {tokens[position + 1]}";
            position += 2;
        }

        return available.Contains(identifier);
    }
}
