using Rendlio.Playground.Api.Conversions;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// The FS-16 §3.1 step 11 queue port, in memory: the exact payloads the ladder sent.
/// </summary>
/// <remarks>
/// The bytes are kept rather than a deserialised object, because §4's contract is the JSON — a
/// member's name, its presence and the message's shape are all things a test has to be able to read
/// off the wire rather than off a type that might have normalised them.
/// </remarks>
internal sealed class RecordingConvertJobQueue : IConvertJobQueue
{
    private readonly Lock _gate = new();
    private readonly List<byte[]> _messages = [];

    /// <summary>Every message sent, in order.</summary>
    internal IReadOnlyList<byte[]> Messages
    {
        get
        {
            lock (_gate)
            {
                return [.. _messages];
            }
        }
    }

    /// <inheritdoc />
    public ValueTask EnqueueAsync(BinaryData payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            _messages.Add(payload.ToArray());
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>A queue whose every send fails, for the step 11 failure path.</summary>
internal sealed class FailingConvertJobQueue : IConvertJobQueue
{
    /// <inheritdoc />
    public ValueTask EnqueueAsync(BinaryData payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        throw new InvalidOperationException("the convert-job queue could not be reached");
    }
}
