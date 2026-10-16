namespace Rendlio.Playground.Email.Mail;

/// <summary>
/// One rendered message, ready for whichever <see cref="IEmailSender"/> is configured.
/// </summary>
/// <remarks>
/// <para>Provider-neutral by construction — there is no Postmark type in the shape — which is what
/// makes replacing the provider one adapter and no template.</para>
/// <para><b>Both parts, deliberately.</b> FS-16 §7's deliverable is a "subject + text/HTML body": the
/// plain-text part is what a text-only client, a screen reader and a spam filter read, and the HTML
/// part is what makes the link clickable for everyone else. A provider that is handed both sends
/// <c>multipart/alternative</c> and the recipient's client picks.</para>
/// <para><b>No attachments, and no slot for one.</b> FS-16 §7 gives this email a summary and a
/// link; the artefacts live behind the result page and expire within the hour (FS-16 §6). Attaching
/// a rendered PDF would put a copy of the submitter's document somewhere this service has no policy
/// for deleting it from.</para>
/// <para><b>No <c>Reply-To</c>.</b> FS-16 §7 names no reply address for the playground and inventing a
/// mailbox would be inventing the contract — see E-OPEN-3 in this lane's README. Replies go to
/// <see cref="From"/>, which is a real address on the verified sending domain.</para>
/// </remarks>
/// <param name="From">The envelope sender, on the verified sending domain.</param>
/// <param name="To">
/// The recipient. The one piece of user data in this process — it must never reach a log, a metric
/// dimension or an exception message.
/// </param>
/// <param name="Subject">The subject line.</param>
/// <param name="TextBody">The plain-text part, footer included.</param>
/// <param name="HtmlBody">The HTML part, carrying exactly the same words.</param>
internal sealed record OutboundEmail(string From, string To, string Subject, string TextBody, string HtmlBody);
