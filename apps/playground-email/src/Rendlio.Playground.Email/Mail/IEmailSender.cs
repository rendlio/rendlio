namespace Rendlio.Playground.Email.Mail;

/// <summary>What the provider said when it accepted a message.</summary>
/// <param name="ProviderMessageId">
/// The provider's own id for the accepted message, so a delivery question can be answered from the
/// provider's activity log without guessing which send it was. FS-16 §7 puts the recipient's address
/// in "the queue message and provider send log" and nowhere else, which makes this id the only handle
/// this service may keep on a delivery.
/// </param>
/// <param name="AcceptedUtc">
/// When the provider said it accepted the message, or <see langword="null"/> when it did not say.
/// Read from the response rather than from a clock: this process has no clock, and a timestamp
/// stamped locally would describe the call returning rather than the provider accepting.
/// </param>
internal sealed record EmailSendResult(string ProviderMessageId, DateTimeOffset? AcceptedUtc);

/// <summary>Thrown by an <see cref="IEmailSender"/> when the provider did not accept a message.</summary>
/// <remarks>
/// <para><see cref="IsTransient"/> is the only thing a caller branches on, and it exists because the
/// two cases have opposite right answers. A 429 or a 5xx is worth the message's remaining deliveries.
/// A rejected recipient or a refused token is not — but the queue is still what retires it: this job
/// leaves a failed message alone either way and lets the <c>dequeueCount</c> threshold do the work, so
/// the flag is what a log line says rather than what the loop does. Recorded because "the provider is
/// down" and "this address will never be accepted" look identical in a counter and need different
/// answers from a human.</para>
/// <para>The message names the provider's error code where there is one, and never the recipient —
/// FS-16 §7 confines the address to the queue message and the provider's log, and an exception message
/// reaches ours.</para>
/// </remarks>
internal sealed class EmailSendException : Exception
{
    /// <summary>Initializes a new instance with a default message, treated as transient.</summary>
    internal EmailSendException()
        : base("The mail provider did not accept the message.")
    {
        IsTransient = true;
    }

    /// <summary>Initializes a new instance with the given message, treated as transient.</summary>
    /// <param name="message">What the provider refused, and why, with no recipient in it.</param>
    internal EmailSendException(string message)
        : base(message)
    {
        IsTransient = true;
    }

    /// <summary>Initializes a new instance with the given message and inner exception.</summary>
    /// <param name="message">What the provider refused, and why, with no recipient in it.</param>
    /// <param name="innerException">The underlying failure.</param>
    internal EmailSendException(string message, Exception innerException)
        : base(message, innerException)
    {
        IsTransient = true;
    }

    /// <summary>Initializes a new instance, stating whether a retry could succeed.</summary>
    /// <param name="message">What the provider refused, and why, with no recipient in it.</param>
    /// <param name="isTransient">Whether the message's remaining deliveries are worth spending.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    internal EmailSendException(string message, bool isTransient, Exception? innerException = null)
        : base(message, innerException)
    {
        IsTransient = isTransient;
    }

    /// <summary>Whether a retry could plausibly succeed — throttling and provider outages, not a rejection.</summary>
    internal bool IsTransient { get; }

    /// <summary>The provider's own error code, when it gave one. Not user data.</summary>
    internal int? ProviderErrorCode { get; init; }
}

/// <summary>
/// Hands a rendered message to the transactional mail provider.
/// </summary>
/// <remarks>
/// <para>A port because FS-16 §7 names Postmark, and naming a
/// provider is not the same as coupling a template to it. The template, the parser and the drain never
/// see a provider type, so replacing Postmark is one adapter and no copy.</para>
/// <para><b>There is only one implementation, and no mode setting selects between implementations.</b>
/// There is no <c>EMAIL_SENDER_MODE</c> with a shipped fake for the developer loop, deliberately. A
/// job deliberately does not. A revision set to a no-op sender would drain the queue, delete every
/// message and send nothing, and the only visible difference would be a counter nobody was watching —
/// so the seam is a constructor parameter the suite substitutes, not a value an operator can set.</para>
/// <para><b>Failures are exceptions, on purpose.</b> A send that did not happen must not read as one
/// that did: the caller decides on the strength of that distinction whether to delete the message, and
/// a returned failure code would have to be checked by every path to reach it.</para>
/// </remarks>
internal interface IEmailSender
{
    /// <summary>Sends <paramref name="email"/>.</summary>
    /// <param name="email">The rendered message.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>What the provider accepted, and when.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="email"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmailSendException">The provider did not accept the message.</exception>
    public Task<EmailSendResult> SendAsync(OutboundEmail email, CancellationToken cancellationToken = default);
}
