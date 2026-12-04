namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <see cref="WireReader"/>'s stated contract, driven directly: <b>every</b> malformed response is
/// a <see cref="RecalcEngineException"/> naming the payload, and a count the buffer cannot back
/// never reaches an allocation.
/// </summary>
/// <remarks>
/// <para>No shim is loaded here. These are the response side's bounds, and the reason they are in
/// this assembly rather than in <c>tests/Rendlio.Recalc.Tests</c> is that
/// <see cref="WireReader"/> is internal and this lane is the one project
/// <c>src/Rendlio.Recalc/Rendlio.Recalc.csproj</c> opens it to — the alternative being a second
/// <c>InternalsVisibleTo</c> on a shipped project for a test seam.</para>
/// <para>What they pin is a type, not an outcome: <see cref="FormattingEvaluation"/> catches
/// <see cref="Exception"/> and turns anything into FS-11 §2.7 (g) case 2's per-rule refusal, so a
/// reader that raised <see cref="OverflowException"/> instead would refuse the same rule with a
/// message about arithmetic. The contract <see cref="WireReader"/>'s own remarks state is that a
/// short buffer is a fault (FS-11 §3.7), and these are the two reads that used to step outside
/// it.</para>
/// </remarks>
public sealed class WireReaderContractTests
{
    /// <summary>A length prefix no <see cref="int"/> can hold — the case that used to overflow.</summary>
    [Fact]
    public void A_length_prefix_above_int_max_is_a_fault_and_not_an_overflow()
    {
        byte[] payload = [0xFF, 0xFF, 0xFF, 0xFF];

        RecalcEngineException failure = Should.Throw<RecalcEngineException>(() =>
        {
            WireReader reader = new(payload, "a length-prefixed string");
            reader.Utf8String();
        });

        failure.Message.ShouldContain("4294967295");
        failure.Message.ShouldContain("a length-prefixed string");
        failure.Status.ShouldBe(RecalcEngineException.NoStatus);
    }

    /// <summary>A count that would size an array before the buffer proved it could fill it.</summary>
    [Fact]
    public void A_count_larger_than_the_bytes_that_follow_it_is_refused_before_it_is_allocated()
    {
        // 0x1000 items, and four bytes in the buffer. The crate's reader answers the same shape the
        // same way on the request side (`Vec::new()`, never `with_capacity`).
        byte[] payload = [0x00, 0x10, 0x00, 0x00];

        Should.Throw<RecalcEngineException>(() =>
        {
            WireReader reader = new(payload, "expression analysis");
            reader.Bounded();
        });
    }

    /// <summary>
    /// The control. Without it every assertion above is satisfied by a reader that refuses
    /// everything.
    /// </summary>
    [Fact]
    public void A_well_formed_string_and_count_are_read_whole()
    {
        byte[] payload = [0x02, 0x00, 0x00, 0x00, (byte)'h', (byte)'i', 0x02, 0x00, 0x00, 0x00, 0x00, 0x00];

        WireReader reader = new(payload, "expression analysis");
        reader.Utf8String().ShouldBe("hi");
        reader.Bounded().ShouldBe(2);
        reader.Bytes(2).Length.ShouldBe(2);
        reader.AtEnd.ShouldBeTrue();
    }
}
