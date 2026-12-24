namespace Rendlio.Cli;

/// <summary>
/// The sentence a denied access gets when the binary runs in a container, where the cause is nearly
/// always the same: the image runs as its own user (10001), and the mounted folder belongs to
/// somebody else.
/// </summary>
internal static class ContainerHint
{
    internal const string Text =
        " In the container, add --user \"$(id -u):$(id -g)\" to docker run, so it works as you, or "
        + "mount a folder that user 10001 may use.";

    /// <summary>The sentence, or an empty string where it does not apply.</summary>
    /// <param name="accessDenied">Whether the failure was a permission.</param>
    /// <param name="host">The host, which knows where it runs.</param>
    /// <returns>Text to append to a remedy.</returns>
    internal static string For(bool accessDenied, CliHost host) =>
        accessDenied && host.IsContainer
            ? Text
            : string.Empty;
}
